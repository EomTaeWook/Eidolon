using Eidolon.Core.Application;
using Dignus.Log;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Eidolon.Core.Domain;
using SkiaSharp;

namespace Eidolon.Core.Infrastructure
{
    public class LoraTrainer
    {
        private readonly ProcessRunner _runner;
        private readonly RuntimeInstaller _installer;
        private readonly JobStore _jobs;
        private readonly TimeProvider _time;

        public LoraTrainer(ProcessRunner runner, RuntimeInstaller installer, JobStore jobs, TimeProvider time)
        {
            _runner = runner;
            _installer = installer;
            _jobs = jobs;
            _time = time;
        }

        public async Task<string> TrainAsync(StudioSettings settings, JobRecord job, TrainingInput training,
            IProgress<WorkProgress> progress, CancellationToken cancellationToken)
        {
            RuntimeLayout layout = new(settings.InstallDirectory);
            _installer.EnsureInstalled(layout, true);
            if (settings.UseCpu == true)
            {
                throw new StudioException(StudioMessageCode.TrainingGpuRequired);
            }
            string modelPath = layout.AssetPath(job.Model);
            if (File.Exists(modelPath) == false)
            {
                throw new StudioException(StudioMessageCode.TrainingModelMissing);
            }
            string jobDirectory = _jobs.DirectoryFor(job.Id);
            string datasetDirectory = _jobs.TrainingDatasetDirectory(job, layout);
            IReadOnlyList<TrainingImageInput> images = await PrepareDatasetAsync(training, datasetDirectory,
                progress, cancellationToken).ConfigureAwait(false);
            job.DatasetImageCount = images.Count;
            job.DatasetImages = images.Select(image => image.Copy()).ToList();
            _jobs.Save(job);
            GenerationPreset imagePreset = new(job.Model.Family);
            string datasetConfig = "[general]\ncaption_extension = \".txt\"\nkeep_tokens = 1\n" +
                "[[datasets]]\nresolution = " + imagePreset.Resolution.ToString(CultureInfo.InvariantCulture) +
                "\nbatch_size = 1\nenable_bucket = true\nbucket_no_upscale = true\n" +
                "[[datasets.subsets]]\nimage_dir = " + QuoteToml(datasetDirectory) +
                "\nnum_repeats = " + TrainingPreset.Repeats.ToString(CultureInfo.InvariantCulture) + "\n";
            string configPath = Path.Combine(jobDirectory, "Dataset.toml");
            await File.WriteAllTextAsync(configPath, datasetConfig, new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            string logPath = Path.Combine(jobDirectory, "Training.log");
            progress.Report(new WorkProgress(StudioMessageCode.CheckingTrainingEnvironment));
            const string validateCode = "import sys,torch; from pathlib import Path; from PIL import Image; " +
                "assert torch.cuda.is_available(), 'NVIDIA GPU is not available: check the driver and GPU installation'; " +
                "paths=[p for p in Path(sys.argv[1]).iterdir() if p.suffix.lower() in ('.png','.jpg','.jpeg','.bmp')]; " +
                "[Image.open(p).verify() for p in paths]; print('Validated images:',len(paths))";
            await _runner.RunAsync(layout.TrainingPython, new[] { "-c", validateCode, datasetDirectory },
                layout.TrainingDirectory, logPath, cancellationToken, _installer.EnvironmentFor(layout),
                stopWithParent: true).ConfigureAwait(false);
            string script = "train_network.py";
            if (job.Model.Family == ModelFamily.Sdxl)
            {
                script = "sdxl_train_network.py";
            }
            string outputName = "Eidolon-" + job.Id.Substring(0, 8);
            string outputDirectory = Path.Combine(jobDirectory, "Output");
            List<string> arguments = new()
            {
                "-u", "-m", "accelerate.commands.launch", "--num_processes", "1", "--num_machines", "1",
                "--mixed_precision", TrainingPreset.Precision, "--dynamo_backend", "no", "--num_cpu_threads_per_process", "2",
                script, "--pretrained_model_name_or_path", modelPath,
                "--dataset_config", configPath, "--output_dir", outputDirectory, "--output_name", outputName,
                "--save_model_as", "safetensors", "--network_module", "networks.lora",
                "--network_dim", TrainingPreset.NetworkDimension.ToString(CultureInfo.InvariantCulture),
                "--network_alpha", TrainingPreset.NetworkAlpha.ToString(CultureInfo.InvariantCulture),
                "--max_train_steps", job.Steps.ToString(CultureInfo.InvariantCulture),
                "--learning_rate", TrainingPreset.LearningRate, "--optimizer_type", TrainingPreset.Optimizer,
                "--mixed_precision", TrainingPreset.Precision, "--save_precision", TrainingPreset.Precision,
                "--seed", job.Seed.ToString(CultureInfo.InvariantCulture), "--cache_latents", "--gradient_checkpointing",
                "--network_train_unet_only", "--max_data_loader_n_workers", "0", "--sdpa"
            };
            if (job.Model.Family == ModelFamily.Sdxl)
            {
                arguments.Add("--no_half_vae");
                arguments.Add("--cache_text_encoder_outputs");
            }
            await File.WriteAllTextAsync(Path.Combine(jobDirectory, "TrainingArguments.json"),
                System.Text.Json.JsonSerializer.Serialize(arguments, new System.Text.Json.JsonSerializerOptions { WriteIndented = true }),
                cancellationToken).ConfigureAwait(false);
            job.State = JobState.Running;
            _jobs.Save(job);
            if (job.Loras.Count > 0)
            {
                arguments.Add("--network_weights");
                arguments.Add(layout.AssetPath(job.Loras[0]));
                arguments.Add("--dim_from_weights");
            }
            progress.Report(new WorkProgress(StudioMessageCode.TrainingStarting));
            DateTimeOffset lastReportAtUtc = DateTimeOffset.MinValue;
            bool hasStepProgress = false;
            object reportGate = new();
            await _runner.RunAsync(layout.TrainingPython, arguments, layout.TrainingDirectory,
                logPath, cancellationToken, _installer.EnvironmentFor(layout), line =>
                {
                    lock (reportGate)
                    {
                        DateTimeOffset now = _time.GetUtcNow();
                        if ((now - lastReportAtUtc).TotalMilliseconds < 250)
                        {
                            return;
                        }
                        Match match = Regex.Match(line, @"(?<step>\d+)/(?<total>\d+)\s*\[");
                        if (match.Success == true)
                        {
                            int step = int.Parse(match.Groups["step"].Value, CultureInfo.InvariantCulture);
                            int total = int.Parse(match.Groups["total"].Value, CultureInfo.InvariantCulture);
                            if (total == job.Steps)
                            {
                                hasStepProgress = true;
                                WorkProgress stepProgress = new(StudioMessageCode.TrainingProgress,
                                    step * 100.0 / total, false, step, total);
                                Match remaining = Regex.Match(line, @"\[[\d:]+<(?<remaining>\d+(?::\d+){1,2})[,\]]");
                                if (remaining.Success == true)
                                {
                                    if (TryParseRemainingTime(remaining.Groups["remaining"].Value, out TimeSpan remainingTime) == true)
                                    {
                                        stepProgress.HasEstimatedRemainingTime = true;
                                        stepProgress.EstimatedRemainingTime = remainingTime;
                                    }
                                }
                                progress.Report(stepProgress);
                                lastReportAtUtc = now;
                                return;
                            }
                        }
                        if (hasStepProgress == false)
                        {
                            progress.Report(new WorkProgress(StudioMessageCode.TrainingRunning));
                            lastReportAtUtc = now;
                        }
                    }
                }, stopWithParent: true).ConfigureAwait(false);
            string trainedPath = Path.Combine(outputDirectory, outputName + ".safetensors");
            if (File.Exists(trainedPath) == false)
            {
                throw new StudioException(StudioMessageCode.TrainingOutputMissing);
            }
            return trainedPath;
        }

        public async Task<IReadOnlyList<TrainingImageInput>> PrepareDatasetAsync(TrainingInput training, string datasetDirectory,
            IProgress<WorkProgress> progress, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Directory.CreateDirectory(datasetDirectory);
            string[] extensions = { ".png", ".jpg", ".jpeg", ".bmp" };
            List<TrainingImageInput> images;
            if (training.Images.Count > 0)
            {
                images = training.Images.Select(image => image.Copy()).ToList();
            }
            else if (training.ImageFiles.Count > 0)
            {
                images = training.ImageFiles.Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(path => new TrainingImageInput
                    {
                        FilePath = path,
                        Background = training.Background
                    }).ToList();
            }
            else
            {
                images = Directory.EnumerateFiles(training.ImageDirectory, "*", SearchOption.AllDirectories)
                    .Where(path => extensions.Contains(Path.GetExtension(path).ToLowerInvariant()))
                    .OrderBy(path => path).Select(path => new TrainingImageInput
                    {
                        FilePath = path,
                        Background = training.Background
                    }).ToList();
            }
            foreach (TrainingImageInput image in images)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (File.Exists(image.FilePath) == false)
                {
                    throw new StudioException(StudioMessageCode.TrainingImagesMissing);
                }
                if (extensions.Contains(Path.GetExtension(image.FilePath).ToLowerInvariant()) == false)
                {
                    throw new StudioException(StudioMessageCode.TrainingImagesMissing);
                }
            }
            if (images.Count == 0)
            {
                throw new StudioException(StudioMessageCode.TrainingImagesMissing);
            }
            int index = 0;
            foreach (TrainingImageInput image in images)
            {
                cancellationToken.ThrowIfCancellationRequested();
                index++;
                string stem = index.ToString("D6", CultureInfo.InvariantCulture);
                if (image.Background == TrainingBackground.White)
                {
                    stem += "_white";
                }
                else if (image.Background == TrainingBackground.Black)
                {
                    stem += "_black";
                }
                string targetStem = Path.Combine(datasetDirectory, stem);
                progress.Report(new WorkProgress(StudioMessageCode.PreparingDataset, index * 100.0 / images.Count, false, index, images.Count));
                await PrepareTrainingImageAsync(image.FilePath, targetStem, image.Background, cancellationToken).ConfigureAwait(false);
                string caption = await ReadTrainingCaptionAsync(image.FilePath, training.Description,
                    cancellationToken).ConfigureAwait(false);
                caption = caption.Trim();
                string combined = training.TriggerWord.Trim();
                if (string.IsNullOrWhiteSpace(caption) == false)
                {
                    bool hasTrigger = caption.Equals(combined, StringComparison.OrdinalIgnoreCase) ||
                        caption.StartsWith(combined + ",", StringComparison.OrdinalIgnoreCase) ||
                        caption.StartsWith(combined + " ", StringComparison.OrdinalIgnoreCase);
                    if (string.IsNullOrWhiteSpace(combined) == true)
                    {
                        combined = caption;
                    }
                    else if (hasTrigger == false)
                    {
                        combined += ", " + caption;
                    }
                    else
                    {
                        combined = caption;
                    }
                }
                await File.WriteAllTextAsync(Path.Combine(datasetDirectory, stem + ".txt"), combined,
                    new UTF8Encoding(false), cancellationToken).ConfigureAwait(false);
            }
            return images;
        }

        internal async Task<string> ReadTrainingCaptionAsync(string imagePath, string description, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            string captionPath = Path.ChangeExtension(imagePath, ".txt");
            if (File.Exists(captionPath) == true)
            {
                return await File.ReadAllTextAsync(captionPath, token).ConfigureAwait(false);
            }
            try
            {
                GenerationMetadata metadata = _jobs.ReadGenerationMetadata(imagePath);
                if (metadata != null)
                {
                    if (string.IsNullOrWhiteSpace(metadata.PositivePrompt) == false)
                    {
                        return metadata.PositivePrompt;
                    }
                    if (string.IsNullOrWhiteSpace(metadata.UserPrompt) == false)
                    {
                        return metadata.UserPrompt;
                    }
                }
            }
            catch (StudioException error)
            {
                LogHelper.Error(error);
            }
            token.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(description) == false)
            {
                return description;
            }
            string name = Path.GetFileNameWithoutExtension(imagePath);
            if (Guid.TryParse(name, out _) == true)
            {
                return string.Empty;
            }
            int separator = name.LastIndexOf('_');
            if (separator >= 0)
            {
                if (Guid.TryParseExact(name.Substring(separator + 1), "N", out _) == true)
                {
                    if (DateTime.TryParseExact(name.Substring(0, separator), "yyyyMMdd_HHmmss_fff",
                        CultureInfo.InvariantCulture, DateTimeStyles.None, out _) == true)
                    {
                        return string.Empty;
                    }
                }
            }
            return name.Replace('_', ' ').Replace('-', ' ');
        }

        private async Task PrepareTrainingImageAsync(string source, string targetStem, TrainingBackground background,
            CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (background == TrainingBackground.Original)
            {
                string target = targetStem + Path.GetExtension(source).ToLowerInvariant();
                await using FileStream input = File.OpenRead(source);
                await using FileStream output = File.Create(target);
                await input.CopyToAsync(output, token).ConfigureAwait(false);
                return;
            }
            SKColor color;
            if (background == TrainingBackground.White)
            {
                color = SKColors.White;
            }
            else if (background == TrainingBackground.Black)
            {
                color = SKColors.Black;
            }
            else
            {
                throw new StudioException(StudioMessageCode.InvalidTrainingBackground);
            }
            await Task.Run(() =>
            {
                try
                {
                    token.ThrowIfCancellationRequested();
                    using SKCodec codec = SKCodec.Create(source);
                    if (codec == null)
                    {
                        throw new StudioException(StudioMessageCode.TrainingImageProcessingFailed, Path.GetFileName(source));
                    }
                    using SKBitmap original = SKBitmap.Decode(codec);
                    if (original == null)
                    {
                        throw new StudioException(StudioMessageCode.TrainingImageProcessingFailed, Path.GetFileName(source));
                    }
                    SKSizeI size = ImageOrientation.GetSize(codec.EncodedOrigin, original.Width, original.Height);
                    using SKBitmap result = new(size.Width, size.Height, SKColorType.Rgba8888, SKAlphaType.Opaque);
                    using SKImage image = SKImage.FromBitmap(original);
                    using (SKCanvas canvas = new(result))
                    {
                        canvas.Clear(color);
                        // The saved PNG has no EXIF data, so turn the pixels the way the photo is shown.
                        canvas.SetMatrix(ImageOrientation.GetMatrix(codec.EncodedOrigin, size.Width, size.Height));
                        canvas.DrawImage(image, 0, 0, SKSamplingOptions.Default, null);
                    }
                    token.ThrowIfCancellationRequested();
                    using SKData png = result.Encode(SKEncodedImageFormat.Png, 100);
                    if (png == null)
                    {
                        throw new StudioException(StudioMessageCode.TrainingImageProcessingFailed, Path.GetFileName(source));
                    }
                    token.ThrowIfCancellationRequested();
                    using FileStream output = File.Create(targetStem + ".png");
                    png.SaveTo(output);
                    token.ThrowIfCancellationRequested();
                }
                catch (OperationCanceledException)
                {
                    throw;
                }
                catch (StudioException)
                {
                    throw;
                }
                catch (Exception error)
                {
                    throw new StudioException(StudioMessageCode.TrainingImageProcessingFailed, error, Path.GetFileName(source));
                }
            }, token).ConfigureAwait(false);
        }

        private bool TryParseRemainingTime(string value, out TimeSpan remainingTime)
        {
            remainingTime = TimeSpan.Zero;
            string[] parts = value.Split(':');
            if (parts.Length < 2)
            {
                return false;
            }
            if (parts.Length > 3)
            {
                return false;
            }
            double seconds = 0;
            foreach (string part in parts)
            {
                if (int.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out int component) == false)
                {
                    return false;
                }
                seconds = seconds * 60 + component;
            }
            remainingTime = TimeSpan.FromSeconds(seconds);
            return true;
        }

        private string QuoteToml(string value)
        {
            return "\"" + value.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "\\r").Replace("\n", "\\n") + "\"";
        }
    }
}
