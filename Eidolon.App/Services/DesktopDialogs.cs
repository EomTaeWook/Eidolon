using Eidolon.App.Localization;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Dignus.DependencyInjection.Attributes;
using Dignus.Log;
using Eidolon.Core.Application;
using Eidolon.Core.Domain;

namespace Eidolon.App.Services
{
    [Injectable(Dignus.DependencyInjection.LifeScope.Singleton)]
    public class DesktopDialogs
    {
        private const string TextureCommand = "map_Kd ";
        private readonly IClassicDesktopStyleApplicationLifetime _desktop;
        private readonly StringHelper _strings;

        public DesktopDialogs(IClassicDesktopStyleApplicationLifetime desktop, StringHelper strings)
        {
            _desktop = desktop;
            _strings = strings;
        }

        public async Task<string> PickFolderAsync(string title)
        {
            IReadOnlyList<IStorageFolder> folders = await _desktop.MainWindow.StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions { Title = title, AllowMultiple = false });
            if (folders.Count == 0)
            {
                return string.Empty;
            }
            using IStorageFolder selectedFolder = folders[0];
            string path = selectedFolder.TryGetLocalPath();
            if (string.IsNullOrEmpty(path) == true)
            {
                throw new InvalidOperationException(_strings.GetString("EidolonText202"));
            }
            return path;
        }

        public async Task<string> PickCodexExecutableAsync()
        {
            string[] executablePatterns = new string[] { "*.exe" };
            if (OperatingSystem.IsMacOS() == true)
            {
                executablePatterns = new string[] { "*" };
            }
            IReadOnlyList<IStorageFile> files = await _desktop.MainWindow.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = _strings.GetString("EidolonText532"),
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("Codex") { Patterns = executablePatterns } }
            });
            if (files.Count == 0)
            {
                return string.Empty;
            }
            using IStorageFile executableFile = files[0];
            string path = executableFile.TryGetLocalPath();
            if (string.IsNullOrEmpty(path) == true)
            {
                throw new StudioException(StudioMessageCode.CodexExecutableNotFound);
            }
            return path;
        }

        public async Task<string> PickReferenceImageAsync()
        {
            IReadOnlyList<IStorageFile> files = await _desktop.MainWindow.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = _strings.GetString("EidolonText440"),
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType(_strings.GetString("EidolonText440"))
                {
                    Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.webp" }
                } }
            });
            if (files.Count == 0)
            {
                return string.Empty;
            }
            using IStorageFile referenceFile = files[0];
            string path = referenceFile.TryGetLocalPath();
            if (string.IsNullOrEmpty(path) == true)
            {
                throw new StudioException(StudioMessageCode.InvalidReferenceImage);
            }
            return path;
        }

        public async Task<IReadOnlyList<string>> PickTrainingImagesAsync(string title)
        {
            IReadOnlyList<IStorageFile> files = await _desktop.MainWindow.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = title,
                AllowMultiple = true,
                FileTypeFilter = new[] { new FilePickerFileType(_strings.GetString("EidolonText140"))
                {
                    Patterns = new[] { "*.png", "*.jpg", "*.jpeg", "*.bmp" }
                } }
            });
            try
            {
                List<string> paths = new List<string>();
                foreach (IStorageFile file in files)
                {
                    string path = file.TryGetLocalPath();
                    if (string.IsNullOrEmpty(path) == true)
                    {
                        throw new StudioException(StudioMessageCode.TrainingImagesMissing);
                    }
                    paths.Add(path);
                }
                return paths;
            }
            finally
            {
                foreach (IStorageFile file in files)
                {
                    file.Dispose();
                }
            }
        }

        public async Task<string> PickProjectFileAsync(string titleKey = "EidolonText749")
        {
            IReadOnlyList<IStorageFile> files = await _desktop.MainWindow.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = _strings.GetString(titleKey),
                AllowMultiple = false,
                FileTypeFilter = new[] { new FilePickerFileType("Eidolon 3D") { Patterns = new[] { "*" + Eidolon.Modeling.ModelingService.ProjectExtension } } }
            });
            if (files.Count == 0)
            {
                return string.Empty;
            }
            using IStorageFile sceneFile = files[0];
            string scenePath = sceneFile.TryGetLocalPath();
            if (string.IsNullOrWhiteSpace(scenePath) == true)
            {
                throw new InvalidOperationException(_strings.GetString("EidolonText202"));
            }
            return scenePath;
        }

        public async Task ExportModelingFileAsync(string sourcePath, params string[] protectedSourcePaths)
        {
            string extension = Path.GetExtension(sourcePath).TrimStart('.');
            string title = _strings.GetString("EidolonText776");
            if (extension.Equals("glb", StringComparison.OrdinalIgnoreCase) == true)
            {
                title = _strings.GetString("EidolonText777");
            }
            bool isObj = extension.Equals("obj", StringComparison.OrdinalIgnoreCase);
            if (isObj == true)
            {
                title = _strings.GetString("EidolonText859");
            }
            using IStorageFile targetFile = await _desktop.MainWindow.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = title,
                SuggestedFileName = Path.GetFileName(sourcePath),
                DefaultExtension = extension,
                FileTypeChoices = new[] { new FilePickerFileType(extension.ToUpperInvariant()) { Patterns = new[] { "*." + extension } } },
                ShowOverwritePrompt = true
            });
            if (targetFile == null)
            {
                return;
            }
            string targetPath = targetFile.TryGetLocalPath();
            if (targetPath != null)
            {
                if (Path.GetFullPath(targetPath).Equals(Path.GetFullPath(sourcePath), StringComparison.OrdinalIgnoreCase) == true)
                {
                    return;
                }
                string normalizedTargetPath = Path.GetFullPath(targetPath);
                if (OperatingSystem.IsMacOS() == true)
                {
                    normalizedTargetPath = normalizedTargetPath.Normalize(System.Text.NormalizationForm.FormC);
                }
                foreach (string protectedSourcePath in protectedSourcePaths)
                {
                    if (string.IsNullOrWhiteSpace(protectedSourcePath) == true)
                    {
                        continue;
                    }
                    string normalizedProtectedSourcePath = Path.GetFullPath(protectedSourcePath);
                    if (OperatingSystem.IsMacOS() == true)
                    {
                        normalizedProtectedSourcePath = normalizedProtectedSourcePath.Normalize(System.Text.NormalizationForm.FormC);
                    }
                    if (normalizedTargetPath.Equals(normalizedProtectedSourcePath, StringComparison.OrdinalIgnoreCase) == true)
                    {
                        throw new InvalidOperationException(_strings.GetString("EidolonText829"));
                    }
                }
            }
            if (isObj == true)
            {
                await ExportObjAsync(sourcePath, targetPath, targetFile);
                return;
            }
            await using Stream sourceStream = File.OpenRead(sourcePath);
            await using Stream targetStream = await targetFile.OpenWriteAsync();
            if (targetStream.CanSeek == true)
            {
                targetStream.SetLength(0);
            }
            await sourceStream.CopyToAsync(targetStream);
        }

        private async Task ExportObjAsync(string sourcePath, string targetPath, IStorageFile targetFile)
        {
            string missingMaterialMessageKey = string.Empty;
            string materialFileName = string.Empty;
            string sourceMaterialPath = Path.ChangeExtension(sourcePath, ".mtl");
            if (HasMaterial(sourceMaterialPath) == false)
            {
                missingMaterialMessageKey = "EidolonText871";
            }
            else if (string.IsNullOrWhiteSpace(targetPath) == true)
            {
                missingMaterialMessageKey = "EidolonText872";
            }
            else
            {
                string targetMaterialPath = FindUnusedPath(targetPath, ".mtl");
                if (TryCopyMaterial(sourceMaterialPath, targetMaterialPath, FindUnusedPath(targetPath, ".png")) == true)
                {
                    materialFileName = Path.GetFileName(targetMaterialPath);
                }
                else
                {
                    missingMaterialMessageKey = "EidolonText872";
                }
            }
            await WriteObjAsync(sourcePath, targetFile, materialFileName);
            if (missingMaterialMessageKey.Length > 0)
            {
                // The geometry is saved, but the user must know that its colors are not.
                throw new InvalidOperationException(_strings.GetString(missingMaterialMessageKey));
            }
        }

        private static bool HasMaterial(string materialPath)
        {
            FileInfo material = new FileInfo(materialPath);
            if (material.Exists == false)
            {
                return false;
            }
            if (material.Length == 0)
            {
                return false;
            }
            try
            {
                if (File.ReadLines(materialPath).Any(IsTextureCommand) == false)
                {
                    return true;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The file is there but cannot be read now. The copy reports that failure.
                LogHelper.Error(error);
                return true;
            }
            // Painted parts read their colors from an image next to the material file.
            return File.Exists(Path.ChangeExtension(materialPath, ".png"));
        }

        private static bool IsTextureCommand(string line)
        {
            return line.StartsWith(TextureCommand, StringComparison.Ordinal);
        }

        private static bool TryCopyMaterial(string sourceMaterialPath, string targetMaterialPath, string targetTexturePath)
        {
            bool hasCopiedTexture = false;
            try
            {
                string[] lines = File.ReadAllLines(sourceMaterialPath);
                if (lines.Any(IsTextureCommand) == true)
                {
                    File.Copy(Path.ChangeExtension(sourceMaterialPath, ".png"), targetTexturePath);
                    hasCopiedTexture = true;
                }
                using FileStream target = new FileStream(targetMaterialPath, FileMode.CreateNew, FileAccess.Write, FileShare.None);
                using StreamWriter writer = new StreamWriter(target, new System.Text.UTF8Encoding(false));
                writer.NewLine = "\n";
                foreach (string line in lines)
                {
                    if (IsTextureCommand(line) == true)
                    {
                        writer.WriteLine(TextureCommand + Path.GetFileName(targetTexturePath));
                        continue;
                    }
                    writer.WriteLine(line);
                }
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                // The geometry is still worth saving. The caller tells the user that its colors are missing.
                LogHelper.Error(error);
                if (hasCopiedTexture == true)
                {
                    TryDelete(targetTexturePath);
                }
                return false;
            }
        }

        private static void TryDelete(string path)
        {
            try
            {
                File.Delete(path);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException)
            {
                LogHelper.Error(error);
            }
        }

        private static async Task WriteObjAsync(string sourcePath, IStorageFile targetFile, string materialFileName)
        {
            const string materialCommand = "mtllib ";
            using StreamReader reader = new StreamReader(sourcePath);
            await using Stream targetStream = await targetFile.OpenWriteAsync();
            if (targetStream.CanSeek == true)
            {
                targetStream.SetLength(0);
            }
            await using StreamWriter writer = new StreamWriter(targetStream, new System.Text.UTF8Encoding(false));
            writer.NewLine = "\n";
            string line = await reader.ReadLineAsync();
            while (line != null)
            {
                bool isMaterialCommand = line.StartsWith(materialCommand, StringComparison.Ordinal);
                if (isMaterialCommand == false)
                {
                    await writer.WriteLineAsync(line);
                }
                else if (materialFileName.Length > 0)
                {
                    await writer.WriteLineAsync(materialCommand + materialFileName);
                }
                line = await reader.ReadLineAsync();
            }
        }

        private static string FindUnusedPath(string objPath, string extension)
        {
            // The save dialog confirms the OBJ only, so an existing material or image file is never replaced.
            string directory = Path.GetDirectoryName(Path.GetFullPath(objPath));
            string name = Path.GetFileNameWithoutExtension(objPath).Replace(' ', '_');
            string path = Path.Combine(directory, name + extension);
            int number = 2;
            while (File.Exists(path) == true)
            {
                path = Path.Combine(directory, name + "-" + number + extension);
                number++;
            }
            return path;
        }

        public Task CopyFileNameAsync(string fileName)
        {
            return _desktop.MainWindow.Clipboard.SetTextAsync(fileName);
        }

        public async Task ExportImageAsync(string source)
        {
            using IStorageFile target = await _desktop.MainWindow.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = _strings.GetString("EidolonText205"),
                SuggestedFileName = Path.GetFileName(source),
                DefaultExtension = "png",
                FileTypeChoices = new[] { FilePickerFileTypes.ImagePng },
                ShowOverwritePrompt = true
            });
            if (target == null)
            {
                return;
            }
            string targetPath = target.TryGetLocalPath();
            if (targetPath != null)
            {
                if (Path.GetFullPath(targetPath).Equals(Path.GetFullPath(source), StringComparison.OrdinalIgnoreCase) == true)
                {
                    return;
                }
            }
            await using Stream input = File.OpenRead(source);
            await using Stream output = await target.OpenWriteAsync();
            if (output.CanSeek == true)
            {
                output.SetLength(0);
            }
            await input.CopyToAsync(output);
        }

        public async Task<bool> ConfirmDeleteAsync(string title, string message)
        {
            Window dialog = new Window
            {
                Title = title,
                Width = 420,
                SizeToContent = SizeToContent.Height,
                CanResize = false,
                ShowInTaskbar = false,
                WindowStartupLocation = WindowStartupLocation.CenterOwner
            };
            Button delete = new Button { Content = _strings.GetString("EidolonText321"), MinWidth = 96 };
            delete.Classes.Add("primary");
            Button cancel = new Button { Content = _strings.GetString("EidolonText322"), MinWidth = 96 };
            delete.Click += (sender, arguments) => dialog.Close(true);
            cancel.Click += (sender, arguments) => dialog.Close(false);
            StackPanel buttons = new StackPanel
            {
                Orientation = Avalonia.Layout.Orientation.Horizontal,
                HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right,
                Spacing = 8
            };
            buttons.Children.Add(cancel);
            buttons.Children.Add(delete);
            StackPanel content = new StackPanel { Spacing = 24 };
            content.Children.Add(new TextBlock { Text = message, TextWrapping = Avalonia.Media.TextWrapping.Wrap });
            content.Children.Add(buttons);
            Border dialogContentBorder = new Border { Child = content, CornerRadius = new Avalonia.CornerRadius(0) };
            dialogContentBorder.Classes.Add("card");
            dialog.Content = dialogContentBorder;
            return await dialog.ShowDialog<bool>(_desktop.MainWindow);
        }

        public async Task OpenFolderAsync(string path)
        {
            Directory.CreateDirectory(path);
            if (await _desktop.MainWindow.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path)) == false)
            {
                throw new InvalidOperationException(_strings.GetString("EidolonText206"));
            }
        }

        public async Task OpenLinkAsync(string url)
        {
            if (await _desktop.MainWindow.Launcher.LaunchUriAsync(new Uri(url)) == false)
            {
                throw new InvalidOperationException(_strings.GetString("EidolonText207"));
            }
        }
    }
}
