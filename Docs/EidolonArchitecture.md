# Eidolon 아키텍처

기준일: 2026-10-11. 현재 구현의 책임 경계와 실행 흐름을 기록한다. 작업 시 지켜야 할 사항은 [작업 규칙](WorkingRules.md), 다국어 생성 절차는 [문자열 데이터 변환](StringData.md)이 소유한다.

## 제품 방향

Eidolon은 Avalonia 기반 Windows 데스크톱 이미지 생성·LoRA 학습 프로그램이다. 실행 환경과 모델을 준비한 뒤 사용자는 자연어 프롬프트를 입력하고 결과를 확인한다. 기본 생성 지침·제외할 요소는 설정에서 관리한다. 생성 파라미터와 ComfyUI 워크플로는 프로그램 내부에서 구성한다.

이미지 생성은 생성 환경에서 ComfyUI 또는 설치된 Codex의 내장 이미지 생성을 선택한다. 공통 지침·제외할 요소는 설정에서 관리한다. ComfyUI의 노드 편집기를 대체하거나 노드 그래프를 화면에 노출하지 않는다. 설치, 모델·LoRA 관리, 생성, 학습, 이어 학습과 학습 결과 등록을 하나의 앱에서 제공한다.

기본 모델은 SDXL Base 1.0, 기본 생성 크기는 1024×1024다. SD 1.5는 가져온 모델의 호환 계열로 지원한다. 코드와 배포에 적용하는 규칙은 [코딩 컨벤션](CodingConvention.md)과 [릴리스 정책](ReleasePolicy.md)이 소유한다.

참고 이미지의 유지할 특징은 기존 Codex 이미지 입력 경로에서 텍스트로 추출하고 App의 참고 입력에서 확인·수정한다. 로컬 프롬프트 변환 모델의 역할은 번역·형식 정리로 유지하며, 요청·수명·실제 프롬프트 기록 계약은 [원본 특징 유지](ImageEditing.md#원본-특징-유지)가 소유한다.

## 솔루션과 의존성

```mermaid
flowchart LR
    Excel[Excel/String.xlsx] --> Export[ExcelToJson · JsonToCSharp]
    Export --> Json[Datas/String.json]
    Export --> Templates[DataContainer/Generated]
    Json --> App[Eidolon.App · Avalonia]
    Templates --> App
    App --> Core[Eidolon.Core]
    App --> Modeling[Eidolon.Modeling · 별도 프로젝트]
    App --> Mcp[MCP.Core · 독립 서브모듈]
    Modeling --> Mesh[내장 메시 · GLB · 미리보기]
    Core --> Comfy[ComfyUI · Python]
    Core --> Codex[Codex · 내장 이미지 생성]
    Core --> Training[sd-scripts · Python]
    Core --> Files[사용자 설정 · 자산 · 작업 파일]
```

| 위치 | 책임 | 주요 타입 |
|---|---|---|
| `Eidolon.Core/Domain/Models`, `Domain` | 기능별 실행 설정·모델·작업·프리셋·진행 모델, 오류 계약 | `StudioSettings`, `ModelAsset`, `JobRecord`, `StudioException`, `WorkProgress` |
| `Eidolon.Core/Application` | 생성·학습 유스케이스, FIFO 큐, seed 공급 계약 | `StudioService`, `StudioWorkQueue`, `ISeedProvider` |
| `Eidolon.Core/Infrastructure` | 엔진 설치, ComfyUI 연결·실행, 학습 실행, 배경 제거, 파일과 자산 저장 | `RuntimeInstaller`, `ComfyEngine`, `ProcessRunner`, `LoraTrainer`, `BackgroundRemovalService`, `AssetLibrary`, `JobStore` |
| `Eidolon.App` | Avalonia 진입점·화면, DI 조립, 템플릿 로딩, 앱 수명 | `Program`, `App`, `MainWindow`, `TemplateDataLoader` |
| `Eidolon.App/ViewModels` | 루트 화면 조합과 기능별 사용자 입력·명령·결과 연결 | `StudioViewModel`, `GenerationViewModel`, `GalleryViewModel`, `TrainingViewModel`, `AssetsViewModel`, `EngineViewModel`, `SettingsViewModel` |
| `Eidolon.App/ViewModels/Models`, `Eidolon.App/Models` | 기능별 화면 항목·선택·입력 모델과 사용자 설정 모델 | `AssetItem`, `GenerationItem`, `GenerationReferenceDraft`, `DesktopSettings` |
| `Eidolon.App/Presenters` | 큐 진입, UI 스레드 복귀, 진행·취소와 예약 작업 수명 | `StudioWorkPresenter`, `StudioWorkState` |
| `Eidolon.App/Services`, `Localization` | 대화상자, 사용자 설정, 언어·테마, 파일 로그와 메시지 번역 | `SettingsStore`, `DesktopSettings`, `StringHelper`, `StudioMessageTemplates` |
| `Eidolon.App/Services/Updates`, `Models/Updates` | 앱 버전·릴리스 조회, 검증 다운로드, OS별 실행 파일·앱 번들 교체·복원과 배포 모델 | `ApplicationUpdateService`, `ApplicationUpdateInstaller`, `WindowsApplicationUpdateInstaller`, `MacOsApplicationUpdateInstaller`, `ApplicationUpdateHelper`, `ApplicationReleaseVersion`, `ApplicationUpdateMessageCode` |
| `Eidolon.Modeling` | AI 부품 명령 요청, 프로젝트 수정, 내장 메시 생성과 내보내기, 작업 폴더의 요청·완료 기록 | `ModelingService`, `ModelingScene`, `ModelingResultStore` |
| `DataContainer/Generated` | Excel에서 생성한 템플릿·컨테이너·로더 | `StringTemplate`, `TemplateContainer`, `TemplateLoader` |
| `Mcp.Core/Controllers`, `Transport`, `Protocol`, `Tools`, `Models` | HttpListener 전송, Dignus DI의 transient JSON-RPC 컨트롤러와 도구 등록·입력 계약 | `McpHttpServer`, `McpDispatcher`, `ToolsCallController`, `McpTool`, `McpServerOptions` |
| `Eidolon.App/Mcp`, `ViewModels/Mcp` | `CreateTools()`·private 처리 메서드로 기존 생성·조회 경계를 연결하고 서버 수명·화면 상태 관리 | `McpService`, `McpViewModel` |
| `Excel`, `Datas`, `ExportTools` | 문자열 원본, 생성 JSON, 변환 도구와 설정 | `String.xlsx`, `String.json` |

Core는 .NET, Dignus.Collections·Dignus.Log와 배경 제거용 ONNX Runtime·SkiaSharp를 사용하며 App, Avalonia, DataContainer, 언어·테마·번역 서비스와 UI 리소스 키를 참조하지 않는다. App은 Core와 DataContainer를 참조하고 Avalonia 및 Dignus DI를 사용한다. DataContainer는 생성 데이터 계약을 제공한다. MCP.Core는 .NET 기본 라이브러리와 Dignus를 참조한다.

`StudioException`은 `StudioMessageCode`와 인자를, `WorkProgress`는 코드·인자·진행률·불확정 진행 여부를 전달한다. App의 `StudioMessageTemplates`가 코드와 Excel 키의 대응을 소유하고 `StringHelper`가 표시 문장을 만든다. Core에 `IStringProvider`를 두지 않는다. 언어·테마를 포함한 전체 사용자 설정은 App의 `DesktopSettings`와 `SettingsStore`가 소유하며 Core에는 실행용 `StudioSettings`를 전달한다.

## 시작, DI와 종료

1. `Program`이 사용자별 Mutex로 앱 중복 실행을 제한하고 `DesktopLogging`과 전역 오류 로그를 구성한다.
2. Avalonia 시작 전에 `TemplateDataLoader.Load`가 생성 `TemplateLoader.Load`와 `InitializeTemplates`를 실행한다.
3. `App`이 Dignus `ServiceContainer`에서 저장소, HTTP 클라이언트, 시간·seed 공급자, 엔진, 유스케이스, 큐, Presenter와 ViewModel을 조립한다. 주요 런타임 서비스와 큐는 앱 공용 인스턴스다.
4. DI로 생성한 `MainWindow`에 ViewModel과 문자열 서비스를 주입한다. Windows에서는 창이 열린 뒤 기존 어셈블리 이름을 창의 `System.AppUserModel.ID`에 지정해 작업 표시줄 정보를 갱신하고, 닫기 전에 해당 속성을 비운다. EXE와 창 아이콘은 기존 `Assets/AppIcon.ico`를 사용한다. 네이티브 속성 모델은 App의 `Models/Windows`, COM 계약은 `Services/Windows/IWindowsPropertyStore.cs`에 두며 [Windows 창 속성 계약](https://learn.microsoft.com/en-us/windows/win32/api/shellapi/nf-shellapi-shgetpropertystoreforwindow)을 따른다. 이어 설정·이력을 읽고 엔진 준비 작업을 예약한다. 초기화 완료 후 기존 `Mcp.StartCommand`로 MCP 서버를 자동 시작한다. 수동 시작과 같은 활성 조건·오류 처리를 사용한다.
5. ComfyUI 생성 방식이면 설정된 주소의 기존 서버에 먼저 연결하고 기존 서버가 없으면 조건에 맞는 로컬 설치 엔진을 실행한다. 설치가 필요한 경우 설정의 엔진 설치·연결으로 안내한다. Codex 방식에서는 ComfyUI 시작을 예약하지 않고 설치된 Codex로 요청할 수 있게 한다.
6. 창을 닫을 때 새 요청을 막고 예약·대기 요청과 현재 작업을 취소한 뒤 큐 종료를 기다린다. 이어 앱 소유 엔진을 정리하고 HTTP 클라이언트와 로그를 종료한다.

View는 DI 컨테이너, HTTP 클라이언트나 별도 작업 큐를 생성하지 않는다. `StudioWorkPresenter`는 비동기 실행과 UI 알림의 수명을 담당한다. 기능별 서비스 호출 뒤 화면 목록·결과를 갱신하는 연결은 ViewModel에 남아 있다. 일반·생성 환경 저장과 자산 수정은 큐 접수 전에 입력·대상을 사본으로 고정한다. 자산 목록은 최신 조회의 결과·오류만 적용하고 목록을 교체할 때 같은 자산의 편집 중인 트리거·분류를 보존한다. Codex 실행 경로가 바뀐 뒤 도착한 이전 모델 조회 오류는 현재 입력에 표시하지 않는다.

`StudioViewModel`은 주입받은 공용 서비스를 기능별 ViewModel에 연결하고 초기화·탐색·언어 변경 전파·종료를 조합한다. `StudioNavigationViewModel`은 탭과 탐색 명령을 소유한다. `StudioSession`은 앱 수명의 토큰, 저장된 설정과 편집 사본, 진행·오류·대기 표시 및 입력 가능 조건을 소유한다. 설정 저장은 기존 `SettingsStore`로만 전달하며 두 번째 설정 저장소·캐시를 만들지 않는다. 기능별 ViewModel은 루트를 참조하지 않고 필요한 자산·설정·생성·학습 경계를 명시적으로 전달받는다. `StudioPanelViewModel`은 명령 등록·오류 표시·공통 알림 구독 해제를 공유한다.

`EngineViewModel`은 설치·연결 요청을 접수할 때 설치 경로·CPU 사용·서버 주소를 고정한다. 실행할 때 현재 저장 설정의 다른 항목을 보존하면서 해당 엔진 항목만 적용한다. `AssetPreviewViewModel`은 이전 이미지 읽기를 취소하고 실제 종료를 기다린 뒤 최신 묶음을 읽으며, 늦은 결과·오류와 다른 묶음의 내보내기 상태를 현재 화면에 적용하지 않는다. `StudioViewModel`은 작업 후 목록 갱신 Task를 추적하고 앱 종료 시 함께 기다린다.

`RuntimeLayout`은 설치 경로·파일 배치를 제공하고 설치 상태 확인은 `RuntimeInstaller.EnsureInstalled`가 기존 주입된 `AtomicJsonFile`로 처리한다. `AssetLibrary`·`JobStore`·`StudioService`도 주입된 `RuntimeInstaller`를 사용한다. 경로 객체에서 저장 구현을 직접 생성하거나 설치 상태의 별도 저장소를 만들지 않는다.

| ViewModel | 소유 책임 |
|---|---|
| `AssetsViewModel` | 기존 `AssetLibrary`를 통한 목록·모델·호환 LoRA 선택, 가져오기·분류·다운로드·삭제 |
| `GenerationViewModel` | 생성·편집의 설명·참고 이미지·시드·배경, 요청 사본, 완료 결과 표시·비트맵 수명과 결과 재사용 |
| `GalleryViewModel` | 기존 `JobStore`를 통한 페이지·선택·미리보기·비트맵 수명, 삭제·저장·편집·학습 연결 |
| `TrainingViewModel` | 두 배경의 이미지 그룹·학습 입력·단계별 준비 조건·취소 표시, 학습 요청과 완료 자산 갱신 |
| `TrainingWorkflowViewModel` | 현재 학습 단계·방문한 단계·이전과 다음 이동, 단계 표시와 안내 |
| `TrainingDatasetViewModel` | 기존 서비스를 통한 학습 폴더 준비 요청·경로·입력 변경에 따른 준비 상태 |
| `EngineViewModel` | 설치·연결·정지·모듈 표시와 엔진 설정 적용 예약 |
| `SettingsViewModel` | 언어·테마·경로·생성 지침 편집, 기존 설정 저장과 즉시 적용 |
| `PromptSettingsViewModel` | 설정 초안의 생성 지침·제외할 요소와 이름을 가진 프리셋 선택·추가·수정·삭제 |

`StudioService.TrainAsync`는 GPU 사용권을 얻은 뒤 엔진 정지·학습·LoRA 등록·엔진 복구를 모두 소유한다. 요청 토큰은 학습 취소를, 앱 수명 토큰은 복구 중단을 담당한다. 취소·실패 후에도 앱이 살아 있으면 엔진을 복구하고 앱 종료 중에는 복구하지 않는다. 복구를 마친 뒤 GPU 사용권을 반환한다. 복구 오류는 별도 `IProgress<Exception>`으로 App에 전달해 학습 결과·원래 실패를 덮어쓰지 않는다. App은 기존 Presenter의 UI 실행 경계에서 오류 진행 콜백을 만들고 번역해 표시하며 프로세스를 직접 재시작하지 않는다.

데이터 모델·DTO는 각 계층의 `Models` 아래에서 기능별로 묶는다. Core 실행 모델은 `Domain/Models`, 설치 기록·Job 헤더·Windows API 구조체는 `Infrastructure/Models`, 화면 항목은 `App/ViewModels/Models`, 사용자 설정은 `App/Models/Settings`에 둔다. 물리적 위치를 정리해도 기존 네임스페이스·직렬화 형식과 저장 경로는 유지한다. `JobHeader`는 기존 `JobStore`가 읽는 헤더 모델이며 독립 저장소를 만들지 않는다.

## 화면 구성

로컬 프롬프트 변환은 엔진 탭에서 설치한다. 설치된 ComfyUI 생성·편집 UI는 `GenerationViewModel`의 변환 명령으로 원문을 정리하고, 완료한 변환 결과로 해당 입력란을 교체한다. 사용자는 같은 입력란에서 확인·수정하고 현재 문자열로 생성한다. 변환 전 원문과 대상 모델을 고정하고 늦은 결과가 현재 입력을 덮어쓰지 않게 하며 일반 생성과 편집의 상태를 분리한다. 변환은 선택 동작이며 생성 때는 입력란의 문자열을 다시 변환하지 않는다. ComfyUI MCP는 대화형 확인 단계를 추가하지 않고 기존 자동 변환 요청 경계를 유지한다. Codex 방식은 UI·MCP 모두 로컬 변환 없이 원문을 기존 이미지 생성·편집으로 바로 전달한다. 변환과 생성은 기존 FIFO를 사용하며 별도 사용 설정은 두지 않고 변환 모델 설치 전에는 기존 입력으로 생성한다. `GenerationViewModel`이 요청에 고정된 설정·원문·체크포인트 안내를 Core의 `PromptConverter`에 전달한다. 태그·문장 등 입력 형식과 관계없이 대상 모델 안내에 따라 태그 또는 자연어 설명을 출력하도록 지시한다. `StudioService.GenerateAsync`의 선택적 `convertedPrompt`는 MCP 자동 변환의 실제 합성에 사용한다. UI는 현재 입력란의 문자열을, MCP는 접수한 원문을 기존 `UserPrompt`에 기록한다. `AssetsViewModel.GetModelPromptGuidance`가 MCP와 변환의 체크포인트 안내를 함께 제공한다. 다면도·학습의 자동 변환과 별도 저장소·상주 서버는 추가하지 않는다. 설치·실행·취소·품질 한계는 [로컬 프롬프트 변환](PromptConversion.md)을 따른다.

새 에셋 제작은 저장된 생성 방식과 관계없이 Codex를 사용한다. Codex는 체크포인트 없이 기준 이미지와 항목별 설명을 기존 생성 경계로 전달하며 모델·LoRA·참고 강도·시드 입력을 표시하지 않는다. 이어 만들기와 재생성은 묶음에 저장된 생성 방식과 지침을 사용한다.

에셋 제작 탭은 정면·좌측·우측·후면 순서의 4방향 다면도 초안을 제공한다. UI·MCP의 신규 묶음은 `AssetCreationService.Prepare`에서 설정 사본의 생성 방식을 Codex로 고정한다. 실행·이어 만들기·재생성은 이미 저장된 묶음의 생성 조건을 읽으며 이전 ComfyUI 묶음도 유지한다. `AssetCreationService`는 기존 `StudioService.GenerateAsync`를 순서대로 호출하고 `JobStore`에 묶음·부분 완료·항목의 원본 Job 연결을 저장한다. `AssetFrameImporter`는 교체 이미지 사본을 준비하고 `AssetSheetExporter`는 공통 캔버스에 PNG·시트·좌표 메타데이터를 내보낸다. `AssetFrameRenderer`는 내보내기의 알파 경계를 측정하며 App의 `AssetImageLoader`는 생성 원본을 미리보기 크기로 읽는다. 원본·생성 메타데이터를 덮어쓰거나 별도 보정 이미지 저장소를 만들지 않는다. 별도 큐·GPU 사용권을 만들지 않는다. 화면·저장·품질 한계 계약은 [에셋 제작](AssetCreation.md)이 소유한다.

3D 모델링은 이미지 한 장이나 기존 다면도에서 Codex의 선언형 부품 명령을 받아 내장 엔진에서 메시를 만든다. App은 화면, 큐, Codex 실행을 연결한다. 별도 모델링 프로젝트가 프로젝트 편집, GLB·쿼드 OBJ·미리보기 생성과 작업 기록을 소유한다. 화면의 결과 버전과 MCP의 피드백 요청은 `ModelingResultStore`가 읽은 같은 기록을 사용한다. 상세 계약은 [3D 모델링](Modeling.md)을 따른다.

MCP의 참고 생성은 호출자가 확정한 유지 특징을 받거나 공식 sampling 응답을 받아 기존 생성 큐에 접수한다. 같은 서버·도구에서 `2025` 초기화·세션의 POST SSE와 `2026-07-28` 요청별 MRTR을 함께 지원한다. 프로토콜 세대·세션·전송 왕복과 도구 문맥은 라이브러리가, 이미지·보호된 재개 상태·요청 사본과 특징 검증은 공통 App 처리 메서드가 소유한다. sampling 미지원 시 직접 특징 입력이나 명시적 생략을 요구하며 로컬 모델로 대신 분석하지 않는다. 상세 계약은 [MCP 연결](Mcp.md#호출자-모델과-유지-특징-왕복)을 따른다.

MCP는 Dignus DI와 Actor Core를 사용하는 `MCP.Core` 라이브러리와 App의 도구 어댑터로 나눈다. 라이브러리는 Core/App을 참조하지 않는다. 일반 HTTP 요청은 라이브러리의 액터 메일박스에 순환 배정하며 액터별 비동기 순차 처리를 제공한다. 액터 수·접수 제한과 수명은 [MCP 라이브러리](../Mcp.Core/README.md)가 소유한다. 도구 호출이 취소되어도 시작한 핸들러의 실제 종료까지 요청 수명 안에서 기다린다. 이미 호스트 큐에 접수한 이미지·학습 업무는 기존 큐의 수명을 따른다. `eidolon_cancel_work`는 UI 스레드에서 전달받은 `work_id`를 `WorkRequest.Id`와 대조해 기다리는 요청이면 그 요청만 폐기하고 실행 중이면 취소 토큰을 즉시 요청한다. 새 큐·취소 저장소는 추가하지 않는다. `eidolon_set_concurrent_jobs`는 `SettingsViewModel.ApplyCodexConcurrentJobs`를 거쳐 동시 작업 수만 저장하고 큐에 적용한다. 학습은 기존 `TrainingViewModel.CancelTrainingAsync`를 사용해 등록 단계 보호를 유지하고 `eidolon_cancel_training`도 학습 전용 도구로 보존한다. `eidolon_clear_pending`은 기존 폐기 콜백으로 대기 업무 전체만 비우며 시작 전 유지 관리 제한도 해제한다. 상태 조회는 `StudioWorkPresenter.GetSnapshot`이 만든 한 번의 사본으로 대기·실행·최근 완료 요청을 읽고 요청별 진행 상태와 현재 업무·학습 취소 가능 여부를 제공한다. 작업자가 요청을 옮기는 순간에 조회해도 요청마다 가장 나중 상태 하나만 남긴다. HTTP 조회·준비·내보내기는 2025·2026 경로의 `notifications/cancelled`로 요청 ID의 토큰을 취소한다. 접수한 취소 신호와 실제 종료·엔진 복구, 완료 파일·삭제의 비가역성을 구분하며 상세 호출 계약은 [MCP 연결](Mcp.md#작업-취소)을 따른다. MCP 학습의 선택적 `resume_lora_id`는 기존 자산 목록에서 LoRA 종류·계열·설치 환경을 확인해 요청 사본의 `TrainingInput.ResumeLora`에 연결하며 UI와 같은 추가 학습·신규 결과 등록 경로를 사용한다. 별도 학습 큐나 이어 학습 상태 저장소를 만들지 않는다. `McpDispatcher`는 `McpControllerBase`를 상속한 타입의 `[Controller("메서드 이름")]`을 검색하고 항상 `LifeScope.Transient`로 등록한다. 인스턴스는 요청·알림마다 새로 resolve한다. 독립 솔루션·프로젝트·MIT 라이선스는 Mcp.Core 서브모듈에서 소유한다. 옵션·도구 목록·콜백은 서버 수명 동안 공유한다. 설정의 MCP 연결 메뉴에서 로컬 HTTP 서버를 켜고 끄며 루트가 종료 수명을 조합한다. 생성·편집은 기존 `GenerationViewModel`·FIFO 큐·서비스를, 조회는 기존 Session·자산·JobStore를 사용한다. 요청별 지침은 설정 사본에 적용하고 저장 설정·프리셋을 바꾸지 않는다. `McpService`의 기존 모델 조회·지침 조회 응답에 `prompt_guidance`를 제공하고 생성 도구·접속 안내에서 대상 체크포인트의 안내를 먼저 읽도록 한다. 기본 제공 파일명 전체·계열에 맞는 안내와 미확인 커스텀 모델의 구분은 App의 AssetsViewModel.GetModelPromptGuidance가 소유하며 MCP 조회와 로컬 프롬프트 변환이 재사용한다. 별도 모델 안내 등록부는 만들지 않는다. 구체적인 태그 근거·인식 한계와 상세 도구·전송·클라이언트 연결은 [MCP 연결](Mcp.md)이 소유한다.

`SettingsView`는 설정 제목 아래 왼쪽에 일반·엔진·MCP 연결·앱 업데이트 메뉴를 두고 오른쪽 본문에 선택한 화면을 표시한다. 각 본문은 가용 너비와 같은 카드 여백을 사용한다. 일반·MCP 연결·앱 업데이트 본문은 각각 스크롤을 제공하고 엔진은 선택한 도구 본문만 스크롤한다. 설정 안의 버튼·입력은 최소 높이 32와 모서리 6, 제목은 16 SemiBold, 설명은 12를 사용한다. `Navigation.SelectedSettingsTab`을 `SelectedIndex`에 양방향으로 연결한다. 기본 0은 일반이며 엔진 1·MCP 연결 2·앱 업데이트 3은 기존 바로가기와 같은 값을 사용한다. `GeneralSettingsView`는 언어와 화면 설정을 나란한 카드에, 이미지 저장 경로를 아래 카드에 두고 로그·데이터 폴더 열기를 별도로 표시한다. 저장 버튼과 적용 안내는 본문 위의 스크롤 밖 영역에 두며, MCP 연결 카드는 서버 상태와 주소를 함께 표시한다. 언어·테마의 즉시 적용과 저장 버튼으로 다음 실행까지 확정하는 기존 동작을 유지한다. 테마·언어는 라디오 버튼으로 즉시 적용하고 설정 저장으로 확정한다. MCP 서버 시작·정지와 앱 업데이트는 각 메뉴의 기존 ViewModel·명령을 사용하며 일반 설정 저장에 포함하지 않는다. `GenerationEnvironmentView`도 왼쪽의 생성 방식·공통 생성 지침·모델·LoRA 메뉴에서 선택한 내용만 오른쪽에 표시한다. 생성 방식은 `GenerationMethodView`의 실행 방식·Codex 실행 모델·경로를, 공통 생성 지침은 기존 `PromptSettingsView`의 지침·제외할 요소·프리셋을 표시한다. 모델·LoRA는 기존 `ModelsView`의 목록·설치·관리 명령을 사용한다. 메뉴 이동은 기존 편집 사본을 유지하며 저장을 실행하지 않는다. `PromptSettingsView`의 지침과 프리셋 관리 입력은 접지 않는다. 프리셋 관리는 표면색과 얇은 테두리로 구분하고 이름 입력 아래에 내용 너비의 추가·수정·삭제 버튼을 모은다. 추가는 primary 스타일로 표시하며 좁은 창에서는 버튼이 줄바꿈된다. 두 화면은 기존 `SettingsViewModel`·`SettingsStore`를 공유하며 `SaveSettingsCommand`는 저장 폴더·언어·테마만, `SaveGenerationEnvironmentCommand`는 생성 방식·Codex 입력·지침·프리셋만 저장한다. 다른 화면의 미저장 입력은 적용하지 않는다. 생성 방식과 공통 생성 지침 화면은 각각 본문 위의 스크롤 밖 실행 영역에 기존 생성 환경 저장 명령과 적용 시점 안내를 표시한다. 두 화면의 생성 방식·지침·프리셋을 함께 저장한다는 범위를 안내하며 모델·LoRA 메뉴에는 이 저장 버튼을 표시하지 않는다. 공통 상태·진행 영역에는 버튼을 두지 않는다. 생성·편집 페이지 제목 옆의 생성 환경 버튼과 입력 패널의 저장된 방식 표시는 같은 환경 화면으로 연결한다. 저장된 방식·모델 표시와 미적용 환경 안내는 기존 Session·SettingsViewModel이 소유한다. Codex 환경 저장은 ComfyUI 조회를 요구하지 않고 ComfyUI 저장은 기존 자산 갱신을 사용한다.

`EngineView`는 공용 설치 폴더 입력·선택을 도구 탭 위 카드에 한 번만 표시한다. 도구 탭에 테두리를 표시하고 선택한 탭은 강조색으로 채운다. 내부 `TabControl.SelectedIndex`는 `Navigation.SelectedEngineToolTab`에 양방향으로 연결하며 0은 ComfyUI(기본), 1은 프롬프트 변환이다. `ShowEngineSettingsCommand`와 시작 중 ComfyUI 설치 필요 안내는 엔진 탭에서 ComfyUI를 선택한다. 도구 선택은 설치 경로·저장 설정을 바꾸지 않는다.

MainWindow는 상단 탐색 메뉴·작업 영역·하단 상태 영역을 세 행으로 구성한다. 브랜드 옆에는 이미지 생성·이미지 편집·생성 결과·에셋 제작·학습 메뉴를 배치하고 생성 환경·설정·사용법은 상단 오른쪽 아이콘으로 연결한다. 좁은 창에서는 작업 메뉴가 줄바꿈된다. 기존 StudioNavigationViewModel의 이동 명령과 선택 상태를 그대로 사용하고 별도 탐색 상태를 만들지 않는다. 작업 영역은 여백 20 안에 페이지 제목과 본문을 배치한다. 생성·편집의 모델·LoRA와 생성 방식은 위쪽 도구 모음에 배치한다. 생성 탭은 도구 모음 아래에 생성 결과 이미지를 표시하고 프롬프트 입력과 요청 버튼은 그 아래 고정 영역에 배치한다. 생성 결과가 없으면 빈 결과 패널을 표시하지 않는다. 편집 탭은 원본·영역 선택 캔버스와 그 아래 입력 영역을 사용하고 참고 이미지·시드·배경·읽기 전용 지침은 너비 260의 오른쪽 옵션 패널에 모은다. 생성·편집 입력칸은 높이 80과 내부 세로 스크롤을 사용하고 실행 버튼은 160×42로 통일한다. 편집의 필수 참고 이미지 안내는 공통 실행 행의 버튼 왼쪽에 배치해 별도 안내 행 때문에 입력 패널 높이가 달라지지 않게 한다. 생성·편집 제목은 20 Bold로 표시한다. 에셋 제작은 너비 300의 입력 패널과 유동 너비 미리보기로 구성한다. 학습의 세 단계는 둥근 선택 면과 번호로 구분한다. 하단 상태·진행 영역은 창 전체 너비를 사용한다. 생성 환경의 생성 방식·공통 생성 지침·모델·LoRA 왼쪽 메뉴는 `SelectedEnvironmentTab`을 사용한다. 설정 내부의 일반·엔진·MCP 연결·앱 업데이트는 `SelectedSettingsTab`으로 선택하며 상단 앱 메뉴는 그대로 유지한다. `StudioNavigationViewModel`의 탭 상수와 `ShowGenerationEnvironmentCommand`·`ShowEngineCommand`·`ShowModelsCommand`로 해당 영역에 직접 연결한다. 엔진 설치는 실행 환경 설치·복구, 서버 연결과 모듈 조회를 담당한다. 모델 설치·삭제는 `ModelsView` 안의 `ModelDownloadsView`에 한 번만 배치하고 모델 폴더 열기·계열·트리거 관리도 같은 자산 서비스를 사용한다. `ModelDownloadItem`의 설치·삭제와 보유 자산 삭제는 기존 Presenter 유지 관리 큐를 사용한다. 외부 서버 자산에서는 파일 삭제를 비활성화한다. 생성 화면에서는 ComfyUI에 사용할 모델·LoRA를 선택한다. 사용법은 환경 선택, ComfyUI 준비, Codex 생성·편집, 모델 관리, 공통 지침, 저장 위치와 학습을 안내하고 기존 탐색 명령으로 해당 탭을 연다.

버튼·입력칸·카드·드롭다운·팝업의 경계는 `App.axaml`의 기존 테마 리소스로 표시한다. 일반 활성 버튼과 LoRA 드롭다운은 강조색 글자·테두리와 옅은 강조 배경, 굵은 글자로 실행 가능 상태를 표시한다. 주요 실행은 기존 primary 스타일의 채운 강조색 배경으로 구분한다. 비활성 버튼은 무채색 배경·글자·테두리와 보통 굵기를 사용한다. 버튼은 상태가 바뀌어도 1px 테두리를 유지하고 마우스 이동·키보드 초점도 테마 리소스로 알린다. 참고 이미지 동작·학습 보조 버튼·결과 동작은 공용 버튼 상태를 따르며 모델·결과 카드는 중립 경계색과 선택 강조색을 사용한다. 선택된 하위 탭·학습 단계·에셋 LoRA는 채운 강조 배경과 대비되는 글자로 구분하며 비활성 상태에서는 무채색을 사용한다. 삭제 확인 창은 기존 card 스타일의 배경·테두리·여백을 사용하고 취소·삭제에 같은 최소 너비를 적용하며 삭제를 주요 동작으로 표시한다. 라이트·블랙 테마는 같은 리소스 키와 상태 구분을 사용한다.

엔진 설정의 설치 경로 입력과 도구 탭은 스크롤 밖에 둔다. ComfyUI는 설치와 연결을 나란한 카드에 두고 모델 관리, 접을 수 있는 모듈 목록, 학습 데이터는 아래에 배치한다. 프롬프트 변환도 같은 카드 여백을 사용한다. 본문 오른쪽은 스크롤바와 내용 사이에 여백을 둔다. `NeedsModelSetup`이 참일 때만 모델 준비 안내와 다음 동작 버튼을 별도로 강조하고 완료 상태를 큰 배너로 반복하지 않는다. `EngineSetupCaption`은 설치·연결 상태, `ModelSetupCaption`·`ModelSetupHint`·`ModelSetupActionCaption`은 준비 상태 확인·모델 미설치·설치 중인 모델명·사용 가능한 모델 수와 다음 동작을 표시한다. 상태는 기존 엔진 연결·자산 목록·`ModelDownloadItem.IsInstalling`에서 읽으며 별도 준비 상태를 저장하지 않는다. 설치·연결 버튼은 내용에 맞는 크기로 배치하고 기술 안내와 설치 모듈 목록은 펼쳐 조회한다. `PrepareModelsCommand`는 준비 상태에 따라 엔진 준비 또는 모델·LoRA 메뉴으로 이동하고 설치 중에도 사용할 수 있다. 엔진 설치를 완료했는데 모델이 없으면 해당 탭으로 이어지고 설치·모델 폴더 열기를 안내한다. 외부 서버에서는 서버 모델 준비와 목록 새로고침을 안내한다. 생성 화면의 빈 모델 선택 영역에도 같은 안내와 이동 버튼을 제공하고 선택 모델이 없으면 생성 요청 버튼을 비활성화한다. 입력 영역의 유지 관리 잠금과 모델 관리 이동을 분리한다.

`ModelsView`는 한 열 페이지의 공용 스크롤을 사용하고 우측 여백 12로 스크롤바 공간을 확보한다. 설치 중에도 목록을 읽고 스크롤할 수 있으며 변경 동작만 기존 유지 관리 조건으로 제한한다. Codex 생성 방식에서는 `NeedsModelSetup`이 로컬 체크포인트 미설치 안내를 표시하지 않는다.

학습 화면은 `TrainingView`·`TrainingViewModel`·기존 Presenter·학습 큐를 사용한다. UI와 MCP의 새 LoRA 학습 요청은 `TrainingViewModel.EnqueueTraining`을 공유하며 같은 `TrainAsync`에서 상태·취소·자산 갱신을 처리한다. MCP의 경로·배경·입력 계약은 [MCP 연결](Mcp.md)이 소유한다. 이미지 선택, 이름·트리거, 학습 설정의 세 단계 중 현재 단계만 표시한다. 상단에는 번호와 위치, 스크롤 밖에는 이전·다음·학습·취소를 둔다. 선택한 첫 이미지의 설명은 비동기로 불러오며 비어 있는 이름과 트리거는 기본값을 제공한다. 사용자가 수정한 내용과 현재 모델 선택을 유지한다. 설명 읽기 중에는 학습 요청을 막고 입력 변경·종료 뒤 늦은 결과는 반영하지 않으며 종료 시 읽기를 기다린다. 폴더 준비·설명 확인을 별도 입력 단계로 요구하지 않는다. `TrainingWorkflowViewModel`은 화면 진행만 소유하고 학습 유스케이스는 기존 Core 경계를 사용한다. 학습 기록 목록은 표시하지 않으며 상태·남은 시간은 공통 하단에 표시하고 완료 LoRA를 생성 화면에 연결한다.

`ModelsView`는 모델·LoRA 폴더 열기·새로고침, 보유 목록과 선택 정보, 새 모델 설치를 세로로 표시한다. 보유 목록은 한 열의 내용 높이 항목을 사용하고 최대 높이 260에서 스크롤한다. 이름·종류·계열·저장된 트리거는 기존 `AssetItem`의 표시 속성을 사용한다. 보유 목록은 전용 `ItemContainerTheme`으로 기본 선택 배경의 중첩을 막고, 선택 시 카드 전체의 옅은 BadgeBrush 배경과 1px 강조 테두리만 표시한다. 모델명은 본문색의 굵은 글자, 종류·계열·트리거는 MutedBrush를 사용하며 선택·마우스 이동·키보드 초점에서 크기와 여백을 유지한다. `Library`·`SelectedAsset`이 목록과 선택을 소유하고 `SelectedItem`은 명시적 양방향 바인딩이다. 선택 정보는 같은 카드의 목록 아래에 표시하며 모델 계열·LoRA 호출 단어·저장·삭제를 접지 않는다. `RefreshAssetsAsync`는 선택 자산 ID를 보존해 정보 수정·목록 조회 뒤에도 선택을 유지하고 삭제된 자산은 선택을 비운다. `DeleteAssetCommand`는 선택한 파일의 실제 삭제를 요청한다. 폴더 열기는 RuntimeLayout의 checkpoints·loras 연결 경로를 사용하며 새로고침이 기존 스캔·서버 조회를 사용한다.

생성과 이미지 편집은 각각 `IsGenerationView`·`IsEditingView`로 탐색하며 `IsGenerationWorkspace`인 경우 같은 모델·LoRA·시드·배경 옵션을 사용한다. 생성 화면은 프롬프트와 선택적 참고 이미지를 입력받고 편집 화면은 실제 편집 원본을 표시한다. `GalleryViewModel`이 완성 이미지의 선택과 미리보기를 관리한다. 갤러리를 다시 조회하면 기존 선택을 복원하고 선택이 없는 경우 카드 목록을 먼저 표시한다. PNG·JSON의 저장은 기존 JobStore가 소유한다. MainWindow의 위쪽 도구 모음에서 모델과 호환 LoRA를 나란히 선택한다. LoRA는 DropDownButton의 목록에서 ToggleButton을 눌러 여러 항목을 적용·해제하고 접힌 상태에서는 선택한 이름을 표시한다. 기존 AssetItem.IsSelected와 AssetsViewModel의 선택 알림을 사용하며 별도 선택 상태를 만들지 않는다. 목록은 최대 높이 240에서 스크롤한다. 5개 이상이거나 검색어가 있을 때만 `LoraSearch`를 표시하며 이름·파일명·호출 단어를 검색한다. `FilteredLoras`는 기존 `Loras`에서 계산한 표시 목록이고 `AssetItem.IsSelected`가 선택을 소유한다. 검색으로 숨겨진 항목도 선택을 유지하고 모델 변경 시 호환 LoRA만 유지한다. 적용 수는 선택한 경우에만 표시하고 전체 이름과 자동 호출 단어는 도움말로 제공한다. 선택 변경 구독은 목록 재구성과 종료 시 해제한다. 생성 탭은 `Prompt`와 선택적 참고 입력, 편집 탭의 `EditingInputsView`는 `EditingPrompt`와 필수 참고 입력을 표시한다. 두 탭 모두 오른쪽 옵션 패널에 참고 이미지를 배치한다. `ReferenceImageInputsView`가 두 탭의 이미지·변경·제거·강도 표시를 공유한다. 빈 참고 상태는 두 탭에서 같은 추가 버튼과 크기 18의 아이콘을 사용한다. 편집에서만 이미지가 없을 때 필수 안내를 표시한다. 선택한 참고 이미지는 크기 48의 축소 이미지와 파일명으로 표시하고 변경·제거를 아래에 둔다. 변경 강도는 같은 옵션 패널의 드롭다운에서 조정하고 상세 안내는 도움말로 제공한다. 두 요청의 `GenerationSubmitCommand`는 기존 `GenerateCommand`·`EditImageCommand`로 연결한다. 생성 방식과 Codex 실행 모델은 위쪽 도구 모음에 짧게 표시하고 프롬프트 입력은 15 크기로 표시한다. Codex 방식의 반복 설명은 도움말로 제공한다. 시드는 오른쪽 옵션 패널에 자동 생성 체크와 숫자 입력을 바로 표시하며 자동 생성 중에는 숫자 입력을 비활성화한다. 공통 생성 지침·제외할 요소도 같은 패널에 읽기 전용 텍스트로 바로 표시하고 별도 팝업이나 중첩 스크롤을 두지 않는다. 요청 버튼과 기존 PendingWorkView는 같은 입력 영역에 둔다. 생성 탭은 도구 모음 아래에 입력·실행 영역을 배치한다. 편집 탭은 원본 캔버스 아래에 고정한다. 다른 탭에서 생성이 끝나면 `GenerationViewModel.ImageGenerated`가 `GalleryViewModel.ShowGeneratedImage`에 새 이미지를 전달한다. 생성 결과 탭에서 저장·프롬프트 재사용·편집을 제공한다. 요청 접수와 하단 상태 영역의 실행 흐름은 유지한다. `CanEditGenerationInputs`는 초기화 완료·종료 여부로 입력 작성을 허용하고 요청 추가는 기존 `CanQueue`가 소유한다.

생성 시드는 `UseRandomGenerationSeed`의 기본 자동 생성 또는 `GenerationSeed`의 직접 입력으로 정한다. 자동 생성에서 직접 입력으로 전환하면 기존 `ISeedProvider`로 새 랜덤 값을 입력칸에 채운다. 결과 재사용은 직접 입력 모드로 전환한 뒤 저장된 시드를 넣어 원래 값을 복원한다. 기존 DI의 `ISeedProvider`를 `StudioViewModel`에 주입하고 큐 추가 시 시드를 한 번 정해 실행 클로저에 고정한다. 직접 입력은 문화권과 무관한 0 이상 `long` 정수만 허용하며 App과 `StudioService.GenerateAsync` 양쪽에서 입력 경계를 확인한다. Core는 전달받은 값을 `JobRecord.Seed`에 기록하고 워크플로·이미지 옆 JSON까지 같은 값을 전달한다. 최근 큐 요청 시드는 실행 영역에서 복사할 수 있고 이미지 미리보기는 `SelectedGeneration.SeedCaption`으로 해당 결과의 값을 표시한다. 별도 시드 설정 파일이나 저장소는 만들지 않는다.

생성 화면의 지침 영역은 `GenerationViewModel.GenerationPositivePrompt`·`GenerationNegativePrompt`로 저장된 설정을 읽기 전용으로 표시하고 설정 저장·초기화 뒤 갱신한다. 별도 요청별 지침 상태와 기본값 불러오기 명령은 두지 않으며 큐 추가 시 설정 사본을 고정한다. 생성 결과 탭의 `PromptDetailsView`는 `GenerationItem.Metadata`의 입력 프롬프트·적용 지침·제외 요소·참고 이미지 조건을 표시한다. 적용 지침은 자동 LoRA 호출 단어 → 사용자 입력 → 설정 지침 순서이며 중복 호출 단어를 추가하지 않는다. 텍스트는 복사할 수 있다. 향후 MCP의 요청별 지침 변경은 [TBD]이며 현재 Core의 `StudioSettings` 사본 전달 경계를 유지한다.

생성 결과 탭의 `ResultsView`는 왼쪽에 현재 설정의 이미지 출력 폴더를 카드 갤러리로, 오른쪽에 선택한 큰 이미지와 프롬프트를 함께 제공한다. 왼쪽 갤러리의 실제 너비에 맞춰 열 수를 바꾸고 카드마다 실제 PNG 한 장과 제목·모델·시각·프롬프트 정보 여부를 표시한다. `GalleryViewModel.Generations`는 일반 이미지와 다면도 묶음을 포함해 현재까지 불러온 카드들을 소유한다. 처음 30개를 조회하고 왼쪽 갤러리를 아래로 스크롤해 끝에 가까워지면 다음 30개를 기존 목록 뒤에 추가한다. 화면을 채우지 못하면 같은 30개 단위로 이어서 불러오며 마지막 묶음은 남은 개수만 추가한다. 실제 Viewport 너비를 220으로 나눈 정수 부분을 열 수로 사용하고 440 미만에서는 한 열로 표시한다. 선택 개수와 선택 도구는 공간이 부족하면 줄바꿈한다. 긴 조회 오류는 최대 높이 100의 스크롤 영역에 표시한다. 창 크기 변경으로 목록을 다시 조회하지 않는다. 전체·일반 이미지·다면도 필터는 기존 조회 경계에서 적용하며 필터 변경 시 처음 30개와 빈 선택으로 돌아가고 스크롤을 맨 위로 옮긴다. 추가 조회는 기존 취소 토큰·이전 조회 종료 대기·요청 번호·앱 종료 경계를 사용하며 이미 불러온 이미지·다면도 묶음을 중복 추가하지 않는다. 추가 조회 중에도 기존 카드의 스크롤·선택·우측 미리보기를 유지하고 새 항목의 썸네일만 읽는다. 필터 변경·새로고침·종료는 이전 추가 조회를 취소하고 사용하지 않는 썸네일을 해제한다. 새로고침은 현재까지 펼친 범위를 다시 읽으며 전체 삭제의 기존 12개 단위 조회와 Core·MCP의 페이지 계약은 유지한다. 추가 조회 오류는 기존 오류 영역에 표시하며 자동 반복하지 않고 새로고침으로 다시 시도한다. `JobStore.LoadGenerationPage`는 출력 폴더 바로 아래 PNG와 같은 이름의 JSON을 사용한다. 갤러리는 `includeImages`·`includeAssetCollections`·`groupAssetCollections`로 필터링과 묶음 표시를 요청하며 그룹화 후 정렬·개수·페이지를 계산한다. 기본 호출은 MCP의 기존 개별 PNG 조회를 유지한다. `GenerationMetadata.AssetCollectionId`·`AssetFrameNumber`·`AssetFrameLabel`이 기존 묶음 소속을 보존하며 새 저장소나 ID를 만들지 않는다. `GenerationImage.CollectionImages`가 전체 멤버를 전달하고 App은 방향별 최신 이미지를 표시한다. 선택한 방향의 개별 이미지가 기존 저장·재사용·편집·학습 대상이다. 묶음 카드는 하나만 선택했을 때 그 묶음의 이미지를 함께 삭제한다. 프롬프트는 해당 이미지와 같은 이름의 JSON에서만 읽는다. Job 폴더는 갤러리 조회의 원본이 아니며 이미지·JSON을 다른 출력 폴더로 함께 옮겨도 조회·재사용할 수 있다. JSON이 없거나 손상되어도 이미지 카드·보기·저장·학습 연결은 유지하고 프롬프트 재사용을 비활성화한다. 별도 인덱스 파일·결과 저장소·이미지 캐시는 만들지 않는다.

페이지 조회와 축소 이미지 디코딩은 UI 스레드 밖에서 처리한다. 현재 페이지의 실제 이미지 파일만 너비 384로 디코딩하며 `GenerationItem`이 표시 수명을 소유한다. 페이지 변경·종료 시 비트맵을 해제한다. 이전 읽기를 취소하고 수명·요청 번호를 확인해 늦게 끝난 결과가 새 페이지를 덮지 않게 하며 종료 시 읽기도 기다린다. 조회 오류는 새로고침 안내와 함께 표시하고 손상된 PNG에는 미리보기 없는 카드를 표시한다. 빈 상태에는 생성 화면으로 이동하는 안내를 제공한다. 시작 시 `MarkInterrupted`는 실행 상태인 Job만 갱신하고 `MigrateGenerationMetadata`가 기존 결과의 JSON을 출력 위치에 추가한다. `JobRecord.HasImageMetadata`로 완료한 이전을 반복하지 않는다. Job 안에만 있던 최종 이미지는 현재 출력 폴더로 복사하고 기존 원본은 보존한다. 임시 파일을 거쳐 게시하며 기존 이미지·JSON은 덮어쓰지 않는다. 이미 별도 출력 폴더에 저장한 결과는 그 위치를 유지한다.

카드는 Avalonia `ListBox`의 `Multiple` 선택을 사용한다. 클릭으로 한 장, Ctrl+클릭으로 개별 추가·해제, Shift+클릭으로 범위를 선택한다. 체크 표시 대신 강조색 테두리로 선택을 표시하며 기본 카드도 기존 BorderBrush의 1px 테두리를 사용한다. 축소 이미지는 `Uniform`으로 전체를 표시한다. `UniformGrid`와 항목·카드의 세로 정렬을 상단에 두어 카드가 화면의 남은 높이까지 늘어나지 않게 한다. 오른쪽 패널 초기 너비는 320이고 280~560 범위에서 가운데 `GridSplitter`로 조절한다. 손잡이와 세로 구분선을 표시하고 마우스 이동·키보드 초점에서 손잡이를 강조한다. 왼쪽 갤러리는 최소 너비 280을 유지하며 기존 실제 너비 변경 경계에서 열 수를 갱신한다. 패널 너비는 View의 열 정의가 소유하고 별도 설정 저장소를 만들지 않는다. 이미지 높이는 260을 유지하고 프롬프트가 남은 세로 공간을 사용한다. `GallerySelection`은 현재까지 불러온 카드의 화면 선택을 소유하며 스크롤 추가 조회에서는 유지하고 필터 변경·새로고침 시 해제한다. 선택 수·선택 해제·선택 삭제는 갤러리 상단에 제공한다. 이전·다음 버튼과 페이지 번호는 표시하지 않고 조회 중에는 갤러리 하단에 기존 다국어 로딩 표시를 제공한다. 결과 탭에서는 첫 클릭 전에도 Ctrl+A로 현재까지 불러온 카드 전체를 선택하며 TextBox·SelectableTextBlock의 텍스트 선택은 가로채지 않는다. Delete는 선택 삭제 확인, 갤러리에서 Escape는 선택 해제다. 카드의 왼쪽 버튼 누름은 터널 단계에서, 키보드 탐색은 항목의 초점 이동에서 `SelectGenerationCommand`를 호출한다. 기존 `SelectedGeneration`·`SelectedResult`·`Preview`가 오른쪽 표시를 소유하며 갤러리 선택·페이지·스크롤은 그대로 유지한다. 오른쪽은 마지막으로 클릭하거나 키보드로 이동한 이미지를 표시하며 선택 해제는 미리보기를 지우지 않는다. 선택 삭제는 `GallerySelection`에 선택한 이미지들만 사용한다. 오른쪽 최상단에는 줄바꿈 가능한 파일명과 파일명 복사 아이콘을 고정한다. `GalleryViewModel.CopyFileNameCommand`가 기존 `DesktopDialogs`를 통해 선택된 개별 이미지의 확장자를 포함한 파일명만 클립보드에 복사한다. 모델·시드·해상도는 이미지 위에, 바로 아래에는 이미지 저장·프롬프트 재사용·이미지 편집·학습 연결을 높이 42와 간격 8의 2×2 버튼 영역에 고정한다. 각 버튼은 같은 중립 배경과 크기 16 아이콘·간격 8을 사용하고 너비 변경으로 동작 순서나 줄 구성이 바뀌지 않는다. 그 아래 독립 스크롤 영역은 입력 프롬프트·적용된 생성 지침·제외할 요소를 먼저 표시하고 LoRA·시각·프롬프트 조회 오류를 이어서 표시한다. 갤러리의 폴더 열기는 현재 출력 폴더를 연다. `TransparencyBackground`가 투명 이미지 뒤에 체크무늬를 표시한다.

프롬프트 재사용은 이미지 옆 `GenerationMetadata`의 사용자 입력·배경 옵션·시드와 현재 목록의 모델·LoRA를 복원하고 생성 지침·제외할 요소는 현재 설정을 유지한다. 자산 ID가 바뀐 경우 같은 설치 루트·파일명·종류·계열로 연결하고 누락된 자산을 알린다. `None`·`Reimagine` 결과는 생성 설명과 생성 탭으로, `Restyle` 결과는 편집 설명과 편집 탭으로 복원한다. 대상 탭의 이전 참고 입력을 지운 뒤 저장된 입력 PNG·강도를 복원하며 다른 탭의 설명·참고 이미지는 유지한다. 참고 파일을 읽을 수 없으면 파일 이름과 빈 입력 상태로 알리고 재선택 전까지 해당 요청을 막는다. `UseResultAsReferenceCommand`는 선택한 최종 이미지를 편집의 참고 입력으로 읽고 그림체 변경 탭으로 연결한다. 기존 JSON·저장 지침은 덮어쓰지 않는다. `BasePositivePrompt`·`HasBasePositivePrompt`와 Core의 `GetBasePositivePrompt`는 이전 형식의 합성 전 지침을 읽는 경계를 유지한다. 새 요청은 LoRA 호출 단어 → 사용자 입력 → 현재 설정 지침 순서다. 재사용은 저장 시드를 직접 지정 모드로 복원하고 현재 프리셋을 사용하며 최종 이미지의 조회는 실행 Job에 의존하지 않는다.

편집 캔버스는 GenerationViewModel.EditingImageData를 표시하고 GalleryViewModel.Preview와 공유하지 않는다. 원본이 없으면 이미지 추가 안내를 표시한다. EditingMaskView는 같은 ReferenceMaskEditor의 브러시 입력·선택 강조를 ShowEditingMaskEditor에 맞춰 켜고 끄므로 표시한 원본과 영역 선택 대상이 일치한다. 별도 미리보기 전환 버튼은 두지 않는다. 완성 이미지는 생성 결과 버튼으로 확인하며 상세 동작은 [이미지 편집](ImageEditing.md)을 따른다.

공통 하단에는 상태 메시지, 진행률, 실행 중인 요청 제목, 예상 남은 시간, 대기 건수와 오류만 표시한다. 버튼과 펼침 동작은 두지 않는다. 긴 오류는 최대 높이 100의 스크롤 영역에서 선택하고 복사할 수 있다. 학습 취소는 `TrainingView`의 요청 버튼 옆에 두며 완료 LoRA 등록 중에는 취소를 제공하지 않는다. 이미지 생성·편집의 실행 중인 요청과 화면에 표시하지 않은 실행 중인 다면도 묶음은 각 화면의 실행 영역에 `RunningWorkView` 행으로 표시하고 행마다 취소를 제공한다. 대기 목록·비우기는 생성 입력 영역과 학습 화면의 `PendingWorkView`가 같은 큐 데이터를 표시한다. 목록은 Flyout으로 열어 본문·미리보기 높이를 늘리지 않고 긴 제목은 줄바꿈하며 목록만 스크롤한다. 준비 중에는 남은 시간 계산 중으로 표시하고 대기 상태에는 중립적인 준비 문구를 사용한다. 상세 프로세스 출력은 파일 로그에 기록한다.

결과 이미지의 다른 이름으로 저장·프롬프트 재사용과 설정 폴더 선택·열기는 작업 실행 중에도 사용한다. 설정은 편집할 수 있으며 저장이 대기 중이면 버튼을 비활성화하고 안내한다. 학습 입력 준비 상태는 `TrainingViewModel.TrainingInputIssue`가 기존 오류 코드로 판별하고 실행 영역의 안내와 요청 버튼 활성화에 함께 사용한다. 실제 모델·파일·학습 실행 검증은 기존 Core 경계를 유지한다.

설정에서 한국어·영어와 라이트·블랙 테마를 즉시 적용하고 설정 저장으로 다음 실행까지 확정한다. 라이트 테마는 청회색 배경 `#F2F5F9`, 작업 패널 `#FFFFFF`, 본문 `#182235`, 강조 `#3154D5`를 사용한다. 블랙 테마는 검정 배경과 `#151A23` 작업 패널, `#8DA9FF` 강조색을 사용한다. 기존 App.axaml의 테마 리소스 키로 색상을 관리하며 FluentTheme의 라이트·블랙 강조색도 맞춘다. 일반 버튼은 중립 배경·본문색·얇은 테두리, 주요 실행은 채운 강조색, 삭제는 ErrorSurfaceBrush·ErrorTextBrush로 구분한다. hover·pressed·disabled는 같은 테마의 컨트롤 템플릿 상태에서 표시한다. 작업 패널은 1px 테두리·반경 12·기본 안쪽 여백 20, 입력칸·버튼은 반경 8을 사용하고 페이지 제목 24·영역 제목 16·본문 14로 구분한다. 선택 메뉴·하위 탭은 BadgeBrush 배경과 AccentBrush 글자로 표시하며 생성 환경의 왼쪽 메뉴는 폭 184와 왼쪽 강조선을 사용한다. 설정은 기존 테마의 하위 탭 스타일을 사용하며 탭마다 한 열·간격·입력과 버튼 크기를 유지한다. 동작 아이콘은 공용 Avalonia 벡터 경로와 소유 버튼의 전경색을 사용한다. 앱 아이콘의 원본·표시 경로·출력 크기는 [앱 아이콘](#앱-아이콘)을 따른다.

생성·편집은 전체 너비의 입력란 하나를 사용한다. 변환 버튼은 프롬프트 아래 왼쪽에 작은 텍스트·태그 아이콘 동작으로 표시하며 성공한 결과가 해당 입력란을 교체한다. 별도 변환문 영역 없이 같은 입력란에서 수정하며 현재 문자열로 생성한다. 기존 변환하기·생성 명령을 사용하고 요청·대기 영역은 입력란 아래에 둔다. 생성 화면의 입력 영역은 모델 도구 모음 아래에 두고 결과 이미지는 생성 결과 갤러리에서 확인한다. 편집 화면의 입력 영역은 아래쪽에 고정하고 나머지 공간을 원본·영역 선택 캔버스에 배정한다. 갤러리는 Viewport 너비에 맞춘 카드 열 수와 기존 선택 동작을 유지하면서 30개 단위 스크롤 추가 조회를 사용하고, 모델 목록은 행의 여백과 간격을 줄인다. 이번 화면 스타일·배치 변경은 빌드·앱 실행·최소 창 크기·테마 전환으로 검증하지 않았다.

생성 환경의 공통 생성 지침 메뉴에 있는 `PromptSettingsView`는 프리셋 선택과 두 프롬프트 입력, 프리셋 이름·추가·수정 동작을 한 영역에 배치한다. `PromptSettingsViewModel`은 별도 설정 사본을 만들지 않고 `StudioSession.SettingsDraft`의 현재 지침과 프리셋 컬렉션을 편집한다. 선택하면 지침·제외할 요소를 불러오고 같은 이름의 중복 항목은 추가하지 않는다. 선택 항목의 이름이나 문구를 바꾸면 수정 동작으로 목록에 반영하거나 다른 이름으로 새 항목을 추가한다. 삭제는 목록과 선택만 해제하고 입력 지침을 유지한다.

프리셋 DTO `PromptPreset`는 `App/Models/Settings`에 두며 식별자·이름·두 문구만 저장한다. `DesktopSettings.PromptPresets`와 `ActivePromptPresetId`를 기존 `SettingsStore`의 `Settings.json`에 함께 저장한다. 이전 설정은 기존 지침을 유지한 채 빈 목록·선택 없음으로 읽는다. `DesktopSettings.Copy`와 설정 저장은 항목을 깊게 복사해 편집 초안이 저장된 설정을 바꾸지 않게 한다. 다시 열 때 선택 항목과 현재 지침을 각각 복원하므로 프리셋을 수정하지 않고 저장한 사용자 지침도 덮어쓰지 않는다. 기존 설정 검증 경계에서 누락·중복 이름과 식별자, 유효하지 않은 선택을 거부하며 손상된 프리셋을 기본값으로 덮어쓰지 않는다. Core에는 실행에 사용할 현재 두 문구만 전달하고 프리셋 저장·선택 책임을 두지 않는다.

## 엔진 설치

사용자가 선택한 폴더 아래 `EidolonRuntime`을 설치한다. 설치 환경이 없는 사용자도 이 경로를 선택해 준비할 수 있다. 설치 소유 기록이 없는 비어 있지 않은 폴더는 덮어쓰지 않는다. 실패·취소 시 설치 상태와 로그를 보존하며 같은 경로에서 복구한다.

설치 모듈 조회도 `RuntimeInstaller.ReadModules`를 통한다. 같은 설치 소유 기록을 읽고 `RuntimeModuleReader`가 파일과 메타데이터에서 구성요소·커스텀 노드의 버전·위치·설치 상태를 반환한다. 생성·학습 Python, ComfyUI, PyTorch·torchvision, sd-scripts와 uv를 표시하며 커스텀 노드는 `custom_nodes`의 Python 모듈과 비활성화 폴더·파일을 읽는다. 버전 정보가 없으면 미확인으로 표시하고 설치 여부와 서버 로딩 성공 여부를 같은 의미로 사용하지 않는다.

App이 `RuntimeModuleItem`으로 이름과 상태 문구를 번역한다. 목록은 선택한 로컬 설치 폴더의 조회 결과이며 별도 파일·캐시 원본을 만들지 않는다. 시작·설치 경로 변경·설치와 복구의 종료 후 갱신하고 수동 새로고침도 제공한다. 경로 변경 전의 늦은 결과는 반영하지 않는다. 파일 조회를 위해 Python이나 ComfyUI를 실행하지 않는다. 기본 외곽선 노드가 없으면 미설치 항목을 표시하며 커스텀 노드 버전은 `__version__` 선언 또는 `pyproject.toml`의 `[project].version`을 읽는다.

`RuntimeLayout`이 경로와 고정 버전의 원본이다. 현재 설정은 다음과 같다.

| 구성요소 | 고정 버전·방식 |
|---|---|
| ComfyUI | `v0.38.0`, 공식 GitHub 태그 압축 |
| sd-scripts | `v0.12.0`, 공식 GitHub 태그 압축 |
| 외곽선 추출 노드 | `comfyui_controlnet_aux` 1.1.5, 원본 GitHub 커밋 `59b1fc411ede8623b2997855b8018f0b3b6cf49f` 압축 |
| uv | `0.12.22` |
| Python | `3.11.17`, 사용자 설치 경로의 로컬 Python |
| PyTorch / torchvision | `2.10.0` / `0.25.0` |
| GPU 패키지 | NVIDIA CUDA 12.8 |

GitHub 소스를 직접 내려받으므로 사용자에게 Git 설치를 요구하지 않는다. uv로 로컬 Python과 생성·학습용 독립 venv를 구성하고 시스템 Python, PATH와 레지스트리를 변경하지 않는다. ComfyUI와 sd-scripts 실행에는 Python이 필요하며 C#이 실행·감시를 담당한다.

`comfyui_controlnet_aux`를 ComfyUI의 `custom_nodes`에 기본 설치해 Canny·Lineart 등의 외곽선 추출 노드를 준비한다. 신규 설치와 기존 설치의 설치·복구에 같은 경로를 사용하며 원본 `requirements.txt`의 의존성은 생성용 Python에만 설치한다. 기존 PyTorch·torchvision의 CPU·CUDA 버전 제약을 적용한다. 이미 있는 노드 소스와 `.disabled` 폴더는 보존하며 비활성화한 노드를 자동으로 다시 활성화하지 않는다. 외부 ComfyUI 서버의 파일은 변경하지 않는다. 학습형 Lineart 등의 보조 가중치는 노드 첫 사용 시 내려받으며 기본 설치에서 모든 전처리기 가중치를 미리 받지 않는다. 설치한 보조 전처리기와 별개로 그림체 편집 워크플로는 ComfyUI 기본 Canny와 계열별 조건 가중치를 사용한다.

UI 부분 고치기(`GenerationReferenceMode.Inpaint`)는 기존 참고 이미지 요청에 마스크 사본을 추가하고 생성 뒤 선택 영역만 원본에 합성한다. 화면·좌표·메타데이터·재사용과 두 생성 방식의 계약은 [이미지 편집](ImageEditing.md)이 소유한다.

ComfyUI의 그림체 편집(`GenerationReferenceMode.Restyle`)은 준비한 원본 이미지에서 기본 `Canny` 노드로 외곽선을 추출하고 `ControlNetLoader`·`ControlNetApplyAdvanced`를 거쳐 양성·음성 조건을 KSampler에 전달한다. Canny 임계값은 ComfyUI 기본값 0.4·0.8, 조건 강도는 기존 `GenerationPreset.OutlineStrength`의 1.0이며 전체 샘플링 구간에 적용한다. SDXL에는 Stability AI Canny Control-LoRA rank 256(774,450,192 bytes), SD 1.5에는 ControlNet 1.1 Canny FP16(722,601,100 bytes)을 사용한다. 기존 `ComfyEngine`이 노드 준비 상태를 확인하고 앱 관리 로컬 엔진이면 `RuntimeLayout.ControlNetsDirectory`에 고정 리비전·SHA-256으로 필요한 계열만 내려받는다. 모델 카드·라이선스도 같은 폴더에 보존한다. 외부 서버에는 파일을 쓰지 않고 정해진 호환 파일과 기본 노드가 없으면 오류를 알리며 조건을 생략하지 않는다. 적용 모델명·강도는 `JobRecord`와 출력 `GenerationMetadata`에 기록한다. 일반 생성·참고 생성·다면도에는 원본 외곽선을 강제하지 않으며 Codex 경로는 기존 내장 이미지 편집을 사용한다. 편집은 앱 화면에서만 요청하며 MCP에는 편집 도구를 두지 않는다. 실제 형태 유지 품질은 이미지 생성 비교로 확인해야 한다.

모델 받기는 선택 사항이며 `AssetLibrary.Downloads`가 SDXL Base 1.0, Stable Diffusion 1.5의 EMA 체크포인트, RealVisXL 4.0, Illustrious XL 0.1의 배포 목록을 소유한다. Illustrious는 SDXL 계열로 기존 생성·학습 경계를 사용한다. `ModelDownload`는 모델명·계열·파일명·용량·고정 리비전 다운로드 URL·SHA-256·라이선스·모델 카드·별도 이용조건 경로를 제공한다. App은 이 목록을 표시하며 별도 다운로드 저장소를 만들지 않는다. 모델 행의 설치 버튼은 선택한 배포 항목을 기존 Presenter 유지 관리 경로에서 `AssetLibrary.DownloadAsync`로 받는다. 기존 `FileDownloader`의 이어받기·해시 확인을 사용하고 완료한 체크포인트는 기존 `ImportAsync`로 계열을 확인해 등록한다. 기본 모델이 비어 있으면 처음 받은 모델을 기본 모델로 저장한다. 모델 라이선스와 원본 모델 카드·별도 이용조건은 설치 폴더의 `Models`에 보존한다. 외부 서버의 자산에는 다운로드를 제공하지 않는다. 엔진 소스와 모델 가중치는 별도 다운로드다.

uv와 목록의 모델은 SHA-256으로 확인하며 중단된 다운로드는 `.part`에서 이어받는다. 압축 해제는 경로 이탈, 링크와 해제 크기를 제한한다. 모든 전이 Python 패키지의 해시 잠금은 아직 구현하지 않았다. GPU 설치는 NVIDIA를 지원하며 CPU 모드는 이미지 생성만 지원한다. 기존 환경의 삭제나 자동 업데이트는 수행하지 않는다.

## 서버 주소와 소유권

접속 설정은 `ServerAddress` 하나이며 기본값은 `http://127.0.0.1:8189`다. 포트와 listen 주소는 URI에서 계산한다. 별도 로컬 포트 입력이나 외부 서버 모드를 현재 설정으로 저장하지 않는다.

| 주소·연결 상황 | 처리 | 연결 후 버튼 |
|---|---|---|
| 해당 주소에 ComfyUI 실행 중 | `/system_stats`로 확인 후 기존 서버에 연결 | 연결 끊기 |
| 서버가 없는 HTTP 루프백 루트 주소, 포트 1024~65535 | 설치된 로컬 Python과 `main.py`로 서버 실행 | 엔진 정지 |
| HTTPS·원격·하위 경로 주소 | 실행 중인 서버에 연결 시도 | 연결 끊기 |
| 로컬 서버와 설치 환경 모두 없음 | 엔진 설치 화면 안내 | 엔진 켜기 |

기존 서버 연결은 로컬 설치 환경 없이도 가능하다. 서버가 없는 원격 주소에 프로세스를 실행하지 않는다. 연결 전 버튼은 로컬 실행 가능한 주소의 엔진 켜기 또는 기존 서버에 대한 서버 연결이다.

주소 입력이 멈춘 뒤 600ms 후 자동 저장·연결한다. 작업 중에는 Presenter가 마지막 변경만 보관하고 FIFO 큐가 비면 적용한다. 변경을 예약하거나 적용하는 동안 새 생성·학습 요청을 막으며 이미 대기 중인 요청의 설정 사본을 유지한다.

`ComfyEngine`이 연결·준비 상태와 생성 통신을, `ProcessRunner`가 프로세스 시작·출력·종료 대기·취소를 소유한다. `EngineConnection`은 서버 주소, 프로세스 소유 여부와 로컬 자산 사용 여부를 전달한다. 소유권과 로컬 자산 사용 여부는 서로 다른 판단이다.

앱이 실행한 ComfyUI는 숨겨 실행하며 `WindowsProcessLifetime`의 Windows Job Object에 연결한다. 앱 종료·비정상 종료 시 자식 프로세스까지 정리한다. 기존 서버에 연결한 경우에는 해당 서버를 앱의 Job Object에 넣지 않고 연결 끊기·앱 종료 때 종료하지 않는다.

기존 설정의 이전 로컬 모드 `EnginePort`와 외부 모드 `UseExternalServer`는 App의 `SettingsStore`에서 주소로 이전한다. 로컬 모드의 포트는 루프백 주소로 변환하고 외부 모드의 주소는 보존한다. 이전 필드는 다음 저장에서 제거하며 다른 알 수 없는 필드는 같은 설정 객체의 `JsonExtensionData`로 보존한다. 재실행 때 주소를 반복 변환하지 않는다.

## 작업 큐

`StudioWorkQueue` 한 개가 생성·학습 요청을 FIFO 순서로 시작한다. 요청은 함께 실행할 수 있는 요청(`WorkRequest.IsConcurrent`)과 단독 요청으로 나뉜다. Codex로 처리하는 이미지 생성·편집, 참고 이미지 특징 읽기와 다면도는 `ConcurrencyLimit`까지 함께 실행한다. ComfyUI 생성·편집, 프롬프트 변환, 학습, 3D 모델링과 유지 관리는 실행 중인 요청이 없을 때 단독으로 시작한다. 맨 앞 요청이 시작 조건을 기다리는 동안 뒤의 요청은 앞지르지 않는다. 실행 중에도 사용자는 다음 요청을 작성하고 추가할 수 있다.

동시 작업 수는 `DesktopSettings.CodexConcurrentJobs`에 저장하고 `StudioSession`이 설정을 읽거나 저장할 때 Presenter를 거쳐 큐에 적용한다. 다면도 묶음은 요청 하나로 세며 네 이미지는 묶음 안에서 순서대로 만든다. Presenter는 요청마다 진행 통로와 마지막 진행 상태를 따로 유지하고 끝난 요청과 시작 전에 폐기한 요청의 ID·제목·결과·오류를 최근 20건까지 메모리에 둔다. 요청 객체는 보관하지 않아 이미지 데이터를 붙잡지 않는다. 두 건 이상 실행 중이면 하단에 실행 건수와 제목을 표시하고 한 건만 남으면 그 요청의 진행 상태로 돌아간다. 오류는 다른 요청이 실행 중인 동안 유지하고 실행 중인 요청이 없을 때 새 요청이 시작되면 지운다.

대기 요청은 Dignus의 `SynchronizedArrayQueue<WorkRequest>`가 소유한다. 요청 실행·취소 신호를 가진 `WorkRequest`는 별도 `Application/WorkRequest.cs`에 두며 외부에는 고유 ID·접수 순번·제목·동시 실행 여부·취소만 공개한다. 접수 순번은 앱을 켠 뒤 큐에 추가한 순서이며 화면 표시에만 사용한다. 추가·스냅샷 열거와 꺼내기의 동기화는 컬렉션 내부에 맡기고 `StudioWorkQueue`에는 직접 작성한 `lock`을 두지 않는다. 대기열에서 꺼내는 곳은 작업자 하나뿐이다. 비우기는 각 요청을, 개별 폐기는 고유 ID가 같은 요청 하나를 폐기 상태로 바꾸며 시작과 폐기는 `Interlocked`로 하나만 성공한다. 폐기한 요청은 작업자가 꺼낼 때까지 대기열에 남을 수 있으므로 폐기 즉시 실행·폐기 콜백의 참조를 놓아 입력 데이터를 붙잡지 않는다. `SemaphoreSlim`은 요청 추가·완료·비우기·동시 작업 수 변경 때 작업자를 깨우는 신호로만 사용한다. 실행 중인 요청 목록은 불변 목록으로 교체해 `Volatile`로 읽고 종료 시 요청 추가 차단은 `Interlocked`로 처리한다. 종료 전에 이미 진입한 추가 호출이 끝난 뒤 대기열을 비우고 실행 취소·작업자 종료를 기다려 신호와 취소 소스를 정리한다. 개별 취소는 요청별 완료 신호를 통해 전달하며 취소 처리 완료를 기다린 뒤 취소 소스를 정리한다. 취소할 요청은 제목이나 순서로 찾지 않고 `WorkRequest`를 직접 가진 화면이나 고유 ID로 지정한다. 다면도의 제작 취소는 불러오기를 마쳐 화면에 표시한 묶음이 실행 중일 때만 제공한다.

요청 추가 시 프롬프트, 설정, 모델·LoRA, 참고 이미지 모드·강도와 학습 입력 값을 고정한다. 참고 이미지의 바이트는 선택 시 읽고 변경하지 않는 사본을 요청에서 참조하므로 이후 이미지 선택·제거·원본 파일 변경이 대기 요청에 영향을 주지 않는다. 학습 이미지·캡션의 파일 내용은 학습 시작 시 작업 폴더로 복사한다. 설치·모델 관리·설정 저장과 연결 변경은 기존 Presenter의 유지 관리 경로를 통한다.

학습 준비·실행 중에는 학습 화면의 고정 실행 영역에서 현재 학습 요청을 취소할 수 있으며 완성 LoRA 등록 중에는 취소를 막는다. 이미지 생성·편집 요청은 `RunningWorkViewModel`이 요청별 취소와 취소 중 표시를 담당한다. 대기 작업 비우기는 아직 시작하지 않은 요청만 제거한다. 대기열은 메모리에 보관하고 앱 종료 시 실행 중인 요청을 내부 수명 관리로 취소한 뒤 대기열을 비우며 다음 실행에 복원하지 않는다. 실제 시작된 작업과 결과는 `JobStore`에 기록한다. 비정상 종료한 실행 작업은 다음 시작에서 중단 상태로 표시하며 자동 재개하지 않는다.

ComfyUI 요청은 해당 작업 ID에 대한 개별 취소를 사용한다. 기존 서버에 전역 interrupt나 전체 서버 큐 삭제를 요청하지 않는다. 개별 취소가 실패하면 안내를 표시하고, 앱 소유 서버에 한해서 서버 정리로 중단할 수 있다.

## 모델과 이미지 생성

로컬 체크포인트는 `Models/checkpoints`, LoRA는 `Models/loras`에 보관하며 `ModelPaths.yaml`로 ComfyUI에 연결한다. 관리 엔진 준비와 목록 갱신 시 실제 `.safetensors`를 읽는다. 생성 화면 상단의 모델·체크포인트 선택은 설치한 모델과 `EidolonRuntime/Models/checkpoints` 및 하위 폴더에 직접 넣은 체크포인트를 같은 `Models` 목록으로 표시한다. 준비된 로컬 환경이나 서버 연결이 있을 때 생성 화면 진입과 수동 새로고침은 `ScanAssetsAsync`를 기존 유지 관리 큐에서 실행한다. 로컬은 `AssetLibrary.ScanAsync`, 서버 자산은 기존 `ComfyEngine.RefreshExternalModelsAsync`를 사용하며 별도 목록 저장소를 만들지 않는다. `RefreshAssetsAsync`는 기존 선택 모델과 LoRA를 유지하고 선택한 모델의 계열에 맞춰 LoRA 목록을 다시 연결한다. 모델명·계열을 표시하고 엔진 파일명은 도움말로 제공한다. 파일이 없는 등록은 목록에서 제외하며 생성·학습 선택에는 준비된 체크포인트만 표시한다.

`SafetensorsInspector`가 텐서와 메타데이터로 SD 1.5·SDXL 계열을 판별하고 미확인 자산은 화면에서 수동 분류한다. 보유 목록의 실제 삭제는 `AssetLibrary.DeleteAsync`, 배포 모델 삭제는 `DeleteDownloadedAsync`를 호출하며 두 진입점은 같은 내부 삭제 경계를 사용한다. App이 자산 이름·대상 경로로 확인받고 실행·대기 작업이 없는 유지 관리 큐에서 처리한다. 삭제 경계는 자산 ID·종류·로컬 설치 루트를 확인하고 `RuntimeLayout.AssetPath`로 체크포인트·LoRA 폴더 안에 경로를 제한하며 파일과 상위 경로의 링크를 거부한다. 배포 모델 삭제에는 체크포인트·배포 파일명 조건을 추가한다. 선택한 가중치와 같은 이름의 `.part`만 삭제하고 등록을 제거한다. 기본 모델을 삭제하면 App이 기본 선택을 비우고 목록을 갱신한다. 사용자 이미지·캡션, 학습 Job 원본과 다른 자산은 변경하지 않는다.

모델 파일은 ComfyUI에 연결한 체크포인트·LoRA 폴더에 넣고 기존 AssetLibrary 스캔으로 조회한다. 스캔에서 확인하지 못한 파일은 건너뛰고 나머지를 등록하며, 모델 새로고침이 끝나면 제외한 파일의 수와 이름을 상태 메시지로 표시한다. 기본 모델 다운로드와 학습 결과 등록은 AssetLibrary.ImportAsync에서 예상 종류를 명시해 가중치를 판별하고 잘못된 산출물 등록을 거부한다.

기본 모델을 지정하지 않으면 SDXL을 먼저 선택한다. 모델과 LoRA 계열은 일치해야 하며 생성 화면에는 선택 모델과 같은 계열의 LoRA를 표시한다. SD3·FLUX·inpainting·refiner 전용 모델은 현재 지원하지 않는다.

기존 서버의 실행 인자에서 현재 Runtime의 `ModelPaths.yaml`이 확인되면 로컬 자산으로 처리해 다운로드·폴더 스캔과 파일 판별을 유지한다. 다른 서버의 자산은 `/models/checkpoints`, `/models/loras`로 읽고 API가 없으면 `/object_info`를 사용한다. 서버별 계열·트리거 정보도 `AssetLibrary`가 소유한다. 실행용 설정의 `UseServerAssets`는 연결 결과를 전달하는 임시 값이며 JSON에 저장하지 않는다.

이미지 생성 흐름은 다음과 같다.

1. 큐에 고정한 입력과 선택 모델·LoRA를 검증한다.
2. 자동 LoRA 호출 단어 → 사용자 프롬프트 → 저장된 설정 지침 순서로 `StudioService.ComposePrompt`에서 합성한다. `AppendLoraTriggers`는 입력·지침과 먼저 추가한 호출 단어를 대소문자·단어 경계 기준으로 확인해 중복을 제외한다. 합성 전 지침과 실제 적용한 내용을 작업에 기록하고 제외할 요소는 요청에 고정한 설정을 사용한다.
3. App이 자동 생성 또는 직접 입력으로 큐에 고정한 시드를 전달하고 `JobStore`에 입력과 시드를 기록한다.
4. `GenerationPreset`과 `ComfyWorkflowBuilder`로 워크플로를 구성한다. 참고 입력이 없으면 기존 `EmptyLatentImage`, 있으면 준비한 참고 PNG를 업로드하고 `LoadImage`·`VAEEncode`를 통해 같은 sampler로 전달한다.
5. ComfyUI `/prompt`로 요청하고 `/ws`, `/history`로 진행·결과를 받는다.
6. `/view`로 원본을 `Jobs/<ID>/Originals/GUID.png`에 보관하고 `OriginalImageFiles`에 기록한다. 필요하면 같은 요청 안에서 배경을 제거한 뒤 최종 PNG와 같은 이름의 프롬프트 JSON을 설정의 `GenerationDirectory` 바로 아래에 함께 저장한다. 최종 파일 이름은 UTC 생성 시각과 GUID로 정하며 이미지 한 장을 갤러리 한 항목으로 표시한다.

App `DesktopSettings.DefaultGenerationDirectory`가 `%LOCALAPPDATA%/Eidolon/Images`를 기본값으로 제공한다. `SettingsStore`가 이전 빈 설정도 기본값으로 정규화하며 명시한 경로는 유지한다. 생성 요청에 고정한 설정으로 `JobStore.SetOutputDirectory`가 실행 Job의 `OutputDirectory`를 정한다. 폴더 변경은 새 요청·갤러리 조회에 적용하고 기존 파일은 이동하지 않는다. 이전 출력 폴더를 다시 선택하면 그 폴더의 이미지·JSON을 조회한다. 출력 이미지의 생성 조건은 같은 이름의 JSON이 소유하고 `SourceJobId`는 추적용이며 절대 이미지 경로를 저장하지 않는다. 실행 상태·원본·학습 데이터·로그는 기존 사용자 데이터의 Job 폴더를 유지한다. 폴더 선택과 폴더 열기는 입력 경로를 대상으로 구분한다.

배경 투명하게는 생성 화면의 입력 옵션이며 큐 추가 시 값을 고정한다. 원본은 Job 폴더에 보관하고 `BackgroundRemovalService`가 `Jobs/<ID>/Processed`에서 처리본을 준비한다. `JobStore.PublishImageAsync`는 최종 PNG를 출력 폴더의 임시 파일로 복사·flush하고 같은 이름의 `GenerationMetadata` JSON을 `AtomicJsonFile.WriteNew`로 게시한 뒤 PNG를 게시한다. 실행 서비스의 기존 `TimeProvider`로 생성 시각을 전달한다. 이미지와 JSON은 새 파일로만 게시하며 기존 파일을 덮어쓰지 않는다. PNG 게시 뒤 Job 저장에 실패해도 완성 이미지·JSON은 보존해 갤러리에서 읽을 수 있다. 처리본은 게시 후 정리하고 원본은 남기며 원본·처리본을 갤러리에 중복 표시하지 않는다.

첫 사용에 IS-Net general-use ONNX 모델과 원본 이용조건이 포함된 고지를 내려받아 사용자 데이터의 `Models/BackgroundRemoval`에 보관하며 배포자의 MD5로 다운로드 완성을 확인한다. 기존 U2Netp 파일은 삭제하거나 새 모델로 사용하지 않는다. 입력은 1024×1024 RGB를 픽셀 최댓값으로 나눈 뒤 채널별 0.5를 빼고, 첫 출력의 단일 채널 마스크를 원본 크기로 확대한다. 비유한 값·잘못된 크기·전경 신뢰도 0.5 미만·변화 없는 마스크는 성공 이미지로 게시하지 않고 구체적 오류로 알린다. 마스크 신뢰도는 대상 보존 품질을 보장하지 않으며 그림에 따라 결과가 달라질 수 있다. C# CPU ONNX 추론과 SkiaSharp PNG 저장을 사용해 ComfyUI에 별도 제거 노드를 설치하지 않는다. 원본 해상도와 기존 알파를 보존하고 처리 실패·취소도 해당 요청 상태로 기록한다. [모델 배포·전처리 계약](https://github.com/danielgatis/rembg/blob/v2.0.67/rembg/sessions/dis_general_use.py), [IS-Net 원본·이용조건](https://github.com/xuebinqin/DIS#7-term-of-use)

이미지 삭제는 작업이 없는 상태에서 App의 선택 이미지 수·대상 파일 안내와 삭제 확인 후 기존 유지 관리 큐를 사용한다. `JobStore.DeleteGenerationImages`는 확인한 PNG와 같은 이름의 프롬프트 JSON을 실제 삭제한다. 비어 있던 묶음 정보 말고는 현재 JSON과 내용이 모두 같은 백업(`.json.bak`)만 함께 삭제하고, 이름만 같은 다른 파일은 남긴다. 선택 삭제는 `GallerySelection`에 선택한 이미지들이나 다면도 묶음 하나, 전체 삭제는 `LoadGenerationPage`로 모은 현재 출력 폴더의 모든 일반 이미지에 적용한다. 삭제 전 출력 루트·파일 부모 경로·PNG 확장자·재분석 지점을 확인하며 폴더를 재귀 삭제하지 않는다. 실행 Job·원본·학습 기록·로그는 유지한다. 삭제한 결과는 Job에서 다시 갤러리로 복원하지 않는다.

생성 프리셋의 원본은 `GenerationPreset`이다. 현재 SDXL은 1024 해상도·30 steps·CFG 5, SD 1.5는 512 해상도·28 steps·CFG 7을 사용한다. 공통 sampler는 `dpmpp_2m`, scheduler는 `karras`이며 기본 화면에서 사용자에게 세부값을 요구하지 않는다.

참고 이미지 입력은 Core의 `GenerationReferenceInput`·`GenerationReferenceMode`가 소유한다. 생성 탭은 참고 입력이 없으면 텍스트 생성, 있으면 `Reimagine`으로 요청하고 기본 강도는 0.65다. 편집 탭은 유효한 이미지를 요구하고 `Restyle`·기본 강도 0.35로 요청한다. 탭으로 작업을 구분하며 별도의 모드 선택 목록은 두지 않는다. 강도 범위는 0.05~0.95이고 낮을수록 원본을 더 유지한다. 정확한 픽셀·구도 고정이나 부분 마스크 편집으로 표현하지 않는다. App의 `GenerationReferenceDraft`는 생성·편집 각각의 화면 입력 바이트·이름·축소 이미지·강도·읽기 요청 번호만 소유하는 메모리 상태다. `ActiveReference`는 현재 탭의 표시·선택·제거를 연결하고 큐 명령은 자신의 입력 상태를 명시적으로 사용한다. 파일 선택 시작 때 대상 상태를 고정해 선택창·비동기 읽기 중 탭 이동이 다른 탭의 입력을 덮지 않게 한다. 기존 `JobStore`가 실행 입력·결과 JSON을 계속 저장하며 별도 영속 저장소·캐시·인덱스는 만들지 않는다. 파일 선택은 `DesktopDialogs`, 바이트 읽기와 128 크기 축소 이미지 디코딩은 UI 스레드 밖의 기존 경계를 사용한다. 오래된 읽기·종료 결과는 반영하지 않고 이미지 변경·제거·종료 시 비트맵을 해제한다. 원본 입력은 32 MiB·4천만 픽셀 이하로 제한한다.

`StudioService.PrepareReferenceImageAsync`는 기존 SkiaSharp로 EXIF 방향을 적용하고 원본 종횡비에 맞춰 모델 프리셋의 긴 변 해상도·8 단위 크기로 정규화한다. 투명 영역은 흰색에 합성하고 `Jobs/<ID>/Inputs/Reference.png`에 새 복사본을 저장하며 원본은 변경하지 않는다. `ComfyEngine`은 연결된 서버의 `/upload/image`에 고유 작업명·Eidolon 하위 폴더로 업로드하고 서버가 반환한 경로를 `LoadImage`에 전달한다. 선택 모델·LoRA·프롬프트·시드·공용 FIFO와 GPU 수명 경계를 그대로 사용하며 별도 생성 프로세스·다운로드 모델·노드 설치는 요구하지 않는다. 최종 배경 제거는 기존 후처리 옵션을 따른다. `JobRecord`와 이미지 옆 `GenerationMetadata`는 참고 모드·원본 이름·준비한 입력 경로·실제 `Denoise`를 보존하며 기존 JSON의 누락 필드는 참고 없음·강도 1.0으로 읽는다. 참고 파일 경로는 로컬 입력 추적·재사용용이고 최종 PNG의 조회·표시에는 필요하지 않다. [ComfyUI 기본 노드 계약](https://github.com/Comfy-Org/ComfyUI/blob/v0.38.0/nodes.py), [이미지 업로드 API](https://github.com/Comfy-Org/ComfyUI/blob/v0.38.0/server.py).

## Codex 이미지 생성

App의 기존 `SettingsStore`가 `DesktopSettings.GenerationBackend`·`CodexExecutablePath`·`CodexModel`과 생성 지침·제외할 요소를 저장한다. 이전 설정에 생성 방식이 없으면 ComfyUI를 사용한다. `GenerationEnvironmentView`와 `SettingsViewModel`은 방식·실행 파일·실행 모델을 선택하고 저장 이후 요청에 적용한다. `CodexModelCatalog`는 같은 실행기 탐색·`ProcessRunner`를 사용해 `codex debug models`의 JSON 카탈로그를 읽는다. 줄 분할 없는 표준 출력 콜백으로 수집하고 표시 가능한 이미지 입력 모델을 목록으로 전달한다. DTO는 Infrastructure의 `Models/Codex`, 화면 항목은 App의 `ViewModels/Models/Settings`에 둔다. 조회는 추론 없이 30초 제한·앱 종료 토큰을 사용하고 종료 시 목록 조회 프로세스 정리를 기다린다. 별도 모델 목록 파일을 만들거나 모델명을 하드코딩하지 않는다. 기본 항목과 저장된 목록 밖 모델은 `CodexModelChoice`로 유지하며 조회 실패는 화면 안내·기존 로그 경계를 사용한다. 카탈로그가 계정의 실제 추론 권한을 보장하지 않는다. 선택한 모델은 `--model`로 전달하고 빈 값은 CLI 기본 모델을 뜻한다. 카탈로그의 `supported_reasoning_levels`는 `CodexReasoningChoice` 선택 목록이 되며 기본 모델 항목에는 목록의 모든 모델이 공유하는 레벨을 둔다. 선택은 `DesktopSettings.CodexReasoningEffort`에 저장하고 값이 있으면 이미지 생성·특징 추출·3D 모델링 호출에 `model_reasoning_effort` 설정으로 전달한다. `JobRecord`와 `GenerationMetadata`가 요청한 값을 기록한다. 실행 모델은 내장 이미지 생성 모델과 구분한다. Core에는 실행 설정 사본을 전달하며 별도 인증·설정·결과 저장소를 만들지 않는다.

생성·편집 버튼은 같은 Presenter FIFO 큐로 요청한다. Codex 요청은 저장된 동시 작업 수까지 함께 실행하며 요청마다 별도 `codex exec` 프로세스와 세션을 사용한다. `StudioService.GenerateAsync`가 생성 방식에 따라 기존 ComfyUI 또는 `CodexImageEngine`으로 전달한다. Codex 방식은 로컬 체크포인트·LoRA·시드·변경 강도를 요구하지 않는다. 이 항목들은 입력에서 숨기고 Codex 결과에는 시드를 표시하지 않는다. 학습은 기존 로컬 모델·Python 경계를 계속 사용한다.

`CodexExecutableLocator`는 명시한 절대 `.exe` 경로 또는 해당 사용자의 Codex 설치 경로·PATH를 조회한다. `CodexImageEngine`은 기존 `ProcessRunner`로 `codex exec --ephemeral`을 숨겨 읽기 전용으로 실행하고 `image_generation`을 활성화한다. 프로세스는 응답을 마치면 스스로 종료하며 세션 기록을 저장하지 않는다. 프롬프트는 표준 입력으로 전달하고 사용자 설정·로그인 파일을 직접 읽거나 복사하지 않는다. `--ignore-user-config`는 사용자 MCP·훅·프로젝트 설정을 적용하지 않으며 기존 Codex 인증은 해당 실행기가 사용한다. `--json`의 표준 출력 이벤트에서 `CodexOutputReader`가 현재 `thread.started`의 세션 ID를 얻고 `--output-schema`·`--output-last-message`로 `image_path`·`error`를 갖는 `CodexImageResult`를 반환받는다. 프로세스 로그와 분리한 표준 출력 콜백을 기존 `ProcessRunner`에 추가하며 일반 텍스트·표준 오류에서 이미지 경로나 세션을 추측하지 않는다. 내장 이미지 생성이 없거나 실패하면 오류·로그를 제공하며 API 키 호출·스크립트·다른 모델 경로로 자동 전환하지 않는다.

사용자 설명과 저장된 생성 지침은 기존 합성 경계를 사용하고 제외할 요소는 원문 그대로 별도 지시로 전달한다. 참고 이미지는 기존 준비 경계에서 EXIF 방향을 적용해 PNG로 보관하며 Codex에서는 원본 크기·알파를 유지한다. `Reimagine`은 새 이미지의 참고, `Restyle`은 그림체 편집 대상으로 전달하고 ComfyUI의 수치 강도를 적용하지 않는다.

`JobStore.ReadGenerationMetadata`는 이미지 옆 JSON의 형식·필수 값·생성 방식을 확인하고 참고 이미지 변경 강도 범위는 ComfyUI 결과에만 적용한다. Codex 결과에 남은 기본 `Denoise=1`은 적용된 변경 강도가 아니며 정상 기록으로 읽는다. 메타데이터 형식 오류는 `InvalidGenerationMetadata`로 전달하고 App이 프롬프트 JSON 오류 문구로 표시한다. 이미지가 없다는 생성 Job 오류와 구분하며 기존 이미지·JSON을 다시 쓰거나 마이그레이션하지 않는다.

Codex 내부 실행 지시문은 App의 `Resources/Codex`에 있는 공통 요청·투명 배경·편집·참고 이미지 텍스트 템플릿이 소유한다. App이 기존 `PackagedResources`로 내장 파일을 읽어 `CodexInstructionTemplates`를 DI에 등록하고 Core 실행기에 주입한다. `CodexImageEngine`은 JSON으로 인코딩한 생성·제외 프롬프트와 옵션별 지시문을 공통 템플릿에 한 번만 채우며 사용자 입력 안의 템플릿 표시는 다시 해석하지 않는다. UI 번역 리소스와 별개인 실행 계약이며 결과 JSON 스키마·경로 검증은 기존 Core 실행기가 소유한다.

Codex는 내장 도구가 만든 원본 PNG의 절대 경로를 반환하며 이미지 복사·이동·삭제나 셸을 통한 결과 경로 검색을 수행하지 않는다. 도구가 생성은 완료했지만 경로를 제공하지 않으면 구조화한 응답의 경로와 오류를 비워 반환한다. 앱은 해당 경로가 Codex 홈의 `generated_images/<현재 세션 ID>` 바로 아래 PNG인지 확인하고 링크 경로·누락 파일·과도한 파일 크기를 거부한다. 앱이 원본을 해당 Job의 고유 `Originals/GUID.png`에 덮어쓰기 없이 복사하므로 읽기 전용 Codex 세션에 Job 폴더 쓰기를 요구하지 않는다. PNG·해상도와 요청한 알파를 확인한 뒤 기존 `JobStore.PublishImageAsync`로 최종 PNG·JSON을 설정 폴더에 게시한다. 반환 경로가 비어 있으면 표준 출력의 현재 세션 ID에 대응하는 폴더 바로 아래 PNG가 정확히 한 장일 때만 가져온다. 경로 없는 응답이 오류를 보고해도 실제 생성 파일의 검증을 거쳐 처리하며 PNG가 없거나 여러 장이면 실패한다. 다른 세션·최근 파일·수정 시각으로 결과를 추측하지 않는다. `JobRecord`·`GenerationMetadata`의 `GenerationBackend`·`CodexModel`이 사용한 방식과 요청한 실행 모델을 보존하고 미지원 확산 파라미터는 적용한 값으로 표시하지 않는다. 실행 모델이 비어 있는 기록은 CLI 기본 모델을 요청한 상태를 뜻한다. 투명 배경은 Codex 도구에 요청하며 ComfyUI용 제거 후처리는 재적용하지 않는다. 요청·결과 스키마·결과 JSON·프로세스 로그는 해당 Job의 `Originals/Codex`에 남는다. 원본의 Job 사본을 확인하고 기록했거나 요청을 취소했으면 앱이 현재 세션의 `generated_images/<세션 ID>` 폴더를 삭제한다. 세션 ID 형식과 링크 여부를 확인해 그 폴더만 지우며 삭제 실패는 로그에 남기고 완료 결과에 영향을 주지 않는다. 실행이나 결과 확인에 실패하면 그 폴더의 이미지를 해당 Job의 `Originals/Recovered`로 옮긴 뒤 폴더를 삭제하고, 옮기지 못한 항목이 있을 때만 폴더를 남긴다. 프로세스와 자식은 기존 앱 소유 수명에 연결해 앱 종료·요청 취소 시 정리한다.

Codex의 내장 이미지 생성과 실행 옵션은 [공식 이미지 생성 문서](https://learn.chatgpt.com/docs/image-generation), [비대화식 실행 문서](https://learn.chatgpt.com/docs/non-interactive-mode), [실행 모델 지정 문서](https://learn.chatgpt.com/docs/developer-commands)를 따른다. 설치된 Codex의 이미지 생성 지원·로그인·사용 한도가 필요하며 실제 이미지 생성 실행 여부는 빌드 성공과 구분한다.

## LoRA 학습과 이어 학습

학습 입력은 로컬 기반 모델, 이름, 트리거, 공통 설명과 흰색·검정색 배경별 선택 이미지다. `TrainingView`는 두 목록을 나란히 표시하고 각 목록에서 이미지 여러 장·폴더 추가, 개별 제거와 목록 비우기를 제공한다. App의 `TrainingImageGroup`이 목록 소속 배경·표시 문구·선택 명령을, `TrainingImageItem`이 파일 경로·파일명·축소 비트맵 수명을 소유한다. 파일 선택은 `DesktopDialogs`를 사용하고 하위 폴더 조회·축소 디코딩은 UI 스레드 밖에서 수행한다. 읽는 동안 학습 요청을 막고 종료·늦은 읽기 결과를 반영하지 않으며 제거·종료 시 비트맵을 해제한다. 빈 목록 높이를 줄이고 이미지가 많으면 제한된 높이 안에서 스크롤한다. 단계 수·트리거의 상세 설명은 도움말로 제공하고 주요 설정과 실행 버튼을 간결하게 유지한다.

Core의 `TrainingImageInput`은 파일 경로와 배경을 소유한다. 요청 추가 시 선택한 두 목록을 `TrainingInput.Images`에 복사하고 이름·트리거·공통 설명·단계 수와 모델 사본을 고정한다. 같은 파일도 배경이 다르면 별도 샘플로 유지한다. `LoraTrainer.PrepareDatasetAsync`가 학습 시작 시 하나의 데이터셋으로 복사한다. 사진의 EXIF 방향을 반영하며 흰색·검정색 합성은 투명·반투명 영역만 채우고 원본·기존 배경·해상도를 보존한다. 기존 폴더·파일 목록을 받는 Core 입력도 유지하며 누락한 배경은 원본 유지다.

학습 데이터 경로는 `RuntimeLayout.TrainingDataDirectory`의 `EidolonRuntime/TrainingData/<작업 ID>`다. `JobStore.TrainingDatasetDirectory`가 관리 경로와 작업 ID를 확인하고 `JobRecord.DatasetDirectory`에 기록한다. `LoraTrainer`가 해당 경로에 순번·배경으로 구분한 이미지와 .txt를 자동 준비한다. 설명은 동일 이름 .txt, 이미지 옆 Eidolon 프롬프트 JSON의 적용 프롬프트, 입력한 공통 설명, 직접 붙인 파일명 순서로 사용한다. 적용 프롬프트가 비어 있으면 JSON의 입력 프롬프트를 사용하고 손상·미지원 메타 정보는 로그에 남겨 다음 설명 원본을 사용한다. 시각·GUID 이름과 제외할 요소는 설명에 넣지 않는다. `JobStore.ReadGenerationMetadata`를 갤러리·학습이 공유하고 트리거는 중복 없이 앞에 붙인다. 이미지 내용 분석·별도 캡션 모델은 사용하지 않는다.

`EngineView`의 학습 데이터 영역은 저장된 엔진 경로를 표시하고 열기·비우기를 제공한다. `EngineViewModel`은 확인 후 기존 유지 관리 큐에서 `JobStore.ClearTrainingDatasets`를 호출한다. 관리 루트의 직속 GUID 하위 폴더만 삭제하며 부모·하위 링크 경로를 거부하고 실제 학습·대기 요청이 있을 때 비활성화한다. 원본·완료 LoRA·Job 기록·로그는 보존한다. 데이터셋 구성과 학습 인자·산출물은 기존 Job 폴더를 사용하며 `Dataset.toml`이 엔진 경로의 데이터셋을 참조한다. 이전 Job 내부 데이터는 이동하지 않는다.

생성 결과의 이 결과로 학습은 선택한 이미지 한 장을 흰색 배경 목록에 추가하고 학습 탭을 연다. 학습 목록이 비어 있던 경우만 생성에 사용한 모델·프롬프트를 채우고 자동 이름·트리거를 제공하고 이어 학습 선택을 초기화한다. 이미 이미지가 있으면 목록과 입력한 학습 설정을 유지한다. 다른 생성 결과를 자동으로 포함하지 않으며 제외할 요소는 캡션에 넣지 않는다. 모델은 현재 자산 ID 또는 같은 설치 루트·엔진 파일명으로 연결하고 누락 시 현재 모델 선택을 유지하고 모델이 없으면 선택을 안내한다.

학습에는 앱이 소유한 로컬 생성 엔진, 로컬 기반 모델과 학습 환경이 필요하다. 기존 서버는 다른 사용자의 GPU 작업과 종료 권한을 보장할 수 없어 학습에 사용하지 않는다. 해당 프로그램에서 기존 서버를 종료하고 Eidolon이 시작하는 로컬 엔진으로 전환하도록 안내한다.

`StudioService`가 학습 전 앱 소유 생성 서버를 멈추고 `LoraTrainer`가 별도 학습 Python으로 sd-scripts를 실행한다. SDXL은 `sdxl_train_network.py`, SD 1.5는 해당 학습 스크립트를 사용한다. 내부 학습값은 `TrainingPreset`과 `LoraTrainer`가 소유하며 기본은 1000 steps, rank·alpha 16, AdamW, 학습률 0.0001, fp16이다. 학습 단계 수는 직접 입력하거나 빠른 학습 300·기본 학습 1000으로 채울 수 있다. 범위는 `TrainingPreset.MinimumSteps`·`MaximumSteps`가 소유하며 UI의 숫자 입력과 Core가 같은 범위를 적용한다. `TrainingInput.Steps`를 큐에 고정하고 `JobRecord.Steps`에 실제 값을 기록한다. `QuickTraining`은 빠른 프리셋 단계 수를 사용한 기록을 나타낸다. 실행 인자와 진행률은 작업의 실제 단계 수를 사용한다.

학습 트리거는 `AssetLibrary`의 완료 LoRA 등록에 보존한다. 이후 생성에서 해당 LoRA를 선택하면 저장된 트리거를 자동으로 프롬프트에 합성하므로 사용자가 다시 입력할 필요가 없다. 가져온 LoRA의 트리거 정보도 같은 자산 저장 경계를 사용한다.

학습 출력의 tqdm 단계 진행에서 남은 시간을 읽어 `WorkProgress.HasEstimatedRemainingTime`·`EstimatedRemainingTime`으로 전달한다. Core는 시간 값만 제공하고 App이 계산 중·예상 남은 시간 문구를 표시한다. 학습 취소는 `TrainingViewModel`이 가진 실행 중인 `WorkRequest`의 취소를 호출한다. `LoraTrainer`의 환경 확인과 학습 실행은 `ProcessRunner`의 `stopWithParent: true`로 기존 `WindowsProcessLifetime`에 등록해 Python과 자식을 앱 소유 수명으로 묶는다. `ProcessRunner`는 취소 시 프로세스 종료 대기 전에 수명 핸들을 닫고 남은 소유 프로세스를 종료한다. 표준 출력·오류 읽기와 로그 직렬화 대기도 같은 취소 토큰을 받아 출력 스트림 종료를 무한히 기다리지 않는다. 출력 읽기 취소는 해당 읽기에서 정리하고 실행 요청은 기존 취소 상태로 완료한다. 준비·학습 중에만 취소를 받으며 완료 LoRA 등록 단계에서는 비활성화한다.

정상 종료 후 산출물을 확인하고 완성 LoRA를 `AssetLibrary`에 등록해 이후 생성에 사용할 수 있게 한다. 학습은 성공했으나 등록이 실패하면 그 상태와 산출물 경로를 보존한다. 학습 완료·실패·취소 뒤 관리 엔진을 복구하며 앱 종료 중에는 다시 시작하지 않는다.

이어 학습은 같은 계열의 로컬 LoRA를 선택해 `--network_weights`, `--dim_from_weights`로 기존 가중치와 rank를 불러온다. optimizer와 스케줄은 새로 시작하므로 학습 체크포인트 전체 재개와 구분한다. 결과는 새 파일로 저장·등록하고 원본 LoRA를 보존한다. 작업 이력에도 기반 LoRA를 기록한다.

## 영속 데이터와 로그

| 소유자 | 위치 | 내용 |
|---|---|---|
| App `SettingsStore` | `%LOCALAPPDATA%/Eidolon/Settings.json` | 생성 방식·Codex 실행 모델·경로·동시 작업 수, 설치·CPU·서버 주소, 언어·테마, 공통 지침·프리셋, 기본 모델, 생성 이미지 폴더 |
| `AssetLibrary` | 같은 사용자 폴더의 `Assets.json` | 설치 루트·서버 주소별 모델 계열, 엔진 이름, 트리거 |
| `JobStore` | 같은 사용자 폴더의 `Jobs/<ID>` | `Job.json`, 원본 이미지 `Originals`, 처리용 이미지 `Processed`, 학습 데이터 경로·산출물, 학습 인자와 로그 |
| `JobStore` 출력 경계 | 설정의 이미지 폴더, 기본은 사용자 데이터의 `Images` | UTC 생성 시각·GUID 이름의 최종 PNG와 같은 이름의 프롬프트 JSON. JSON은 입력·생성 지침·제외 요소·모델·LoRA·배경 옵션·시드·해상도·파라미터·생성 시각을 보존하며 갤러리는 실제 파일을 조회 |
| `BackgroundRemovalService` | `%LOCALAPPDATA%/Eidolon/Models/BackgroundRemoval` | 첫 사용에 내려받는 IS-Net general-use ONNX 모델과 원본 이용조건 고지 |
| `RuntimeInstaller` | `<선택한 폴더>/EidolonRuntime/Runtime.json` | 설치 소유자, 스키마, 상태, 버전 |
| `DesktopLogging` | `%LOCALAPPDATA%/Eidolon/Logs/Eidolon.log` | Dignus.Log 앱 로그 |
| `ProcessLogFile` | `EidolonRuntime/Logs/Install.log`, `Engine.log`, 작업 폴더의 `Training.log` | 설치·생성 엔진·학습 stdout/stderr |

각 개념의 읽기·쓰기는 해당 소유자를 통한다. ViewModel 목록은 화면 표시용이다. `AtomicJsonFile`은 임시 파일에 쓴 뒤 교체하고 이전 파일을 `.bak`으로 보존한다. 손상되거나 지원하지 않는 스키마를 기본값으로 덮어쓰지 않는다. 기존 파일에 없는 선택 필드는 기본값으로 읽으며 언어·테마 필드가 없으면 OS 언어와 라이트 테마를 사용한다.

`DesktopLogging`은 프로세스 진입부터 종료까지 Dignus.Log 타깃을 관리한다. `ProcessLogFile`은 개별 프로세스 출력 파일 타깃을 관리한다. 로그는 일별 회전하고 최대 7개를 보관한다. 현재 상태와 진행률은 App이 Core의 메시지 코드를 번역해 하단에 표시한다.

사용법 화면의 생성·이미지 편집·학습 안내는 각각 기존 탭 이동 명령에 연결한다. 편집 안내에는 필수 이미지와 그림체 설명, 모델·LoRA, 변경 강도, 원본 보존 및 생성 결과에서의 편집 연결을 설명한다.

## 앱 업데이트

앱 버전과 업데이트는 App이 소유하며 Core는 해당 타입·메시지 코드를 참조하지 않는다. 설정의 앱 업데이트 탭에서 `AppUpdateView`·`AppUpdateViewModel`이 현재 버전·정식 릴리스 조회·설치·진행·취소를 제공한다. 현재 버전과 조회된 최신 정식 버전은 업데이트 카드 위의 두 줄로 표시하며, 조회 결과가 없으면 최신 버전은 대시로 표시한다. 조회 상태는 그 아래 문구로 구분하고, 실행 버튼과 릴리스 내용 보기는 그 아래에 배치한다. `StudioViewModel.InitializeAsync`는 화면 초기화 후 `CheckOnStartup`으로 조회만 한 번 시작하고 완료를 기다리지 않는다. 자동 조회와 수동 조회는 기존 `_checking`·요청 취소·종료 대기를 공유하며 다운로드·설치는 기존 사용자 명령으로만 진행한다. 업데이트 후 재시작 결과 표시가 있으면 자동 조회를 생략한다. App의 `Services/Updates`는 조회·검증 다운로드·설치 준비·보조 실행을 나누고 배포용 버전·업데이트 모델과 메시지 코드는 `Models/Updates`에 둔다. `ApplicationUpdateException`은 App의 독립 예외이며 `ApplicationUpdateMessageTemplates`·`StringHelper`가 번역한다. 업데이트 진행은 App의 `StudioSession` 표시 상태에 반영한다. HTTP와 DI는 기존 App 조립 경계를 사용한다. 설치는 기존 유지 관리 큐를 사용하고 App의 재시작 Presenter가 기존 닫기를 요청한다. `Program`은 정상 UI 종료 뒤에 설치를 승인한다. 보조 전용 진입점은 UI와 사용자 설정을 초기화하지 않으며 원래 프로세스가 종료된 뒤 파일을 교체한다. 단일 파일 배포와 교체·복원 계약은 [앱 업데이트](ApplicationUpdate.md)를 따른다.

## 다국어와 템플릿

문자열 원본은 `Excel/String.xlsx`의 Data·Define 시트다. ExcelToJson → JsonToCSharp 순서로 `Datas/String.json`과 `DataContainer/Generated`를 생성한다. 자세한 명령과 산출물 계약은 [StringData](StringData.md)를 따른다.

Debug에서는 출력 폴더의 `Datas`를 먼저 읽고 배포 시 App의 내장 JSON 리소스를 읽는다. 공용 `StringHelper`가 생성 `TemplateContainer<StringTemplate>`에서 문자열을 조회하고 `LanguageService`가 화면 리소스에 반영한다. 별도 번역 사전이나 병렬 문자열 원본을 만들지 않는다. 사용자 프롬프트·캡션·모델 이름과 외부 도구의 원문은 번역하지 않는다.

## 개발과 배포 경계

개발 SDK는 .NET 10, 대상은 `net10.0`, UI는 Avalonia 12.1.4이다. 이미지 처리용 SkiaSharp는 4.153.1을 사용한다. 앱 배포와 자동 업데이트는 Windows x64·macOS ARM64·x64를 대상으로 한다. 운영체제별 업데이트 설치 담당은 App에서 DI로 선택하고 조회·다운로드·큐·종료 승인 수명은 공유한다. 로컬 엔진·학습·프롬프트 변환기 설치는 Windows x64를 대상으로 하며 macOS는 Codex와 외부 ComfyUI 연결을 사용한다. 세부 배포 계약은 [앱 업데이트](ApplicationUpdate.md)를 따른다.

`WindowsX64.pubxml`은 win-x64 자체 포함 단일 EXE, 네이티브 라이브러리 포함, 트리밍 비활성화, 압축과 임베디드 디버그 정보를 설정한다. 필수 UI·문자열·고지 리소스는 앱에 포함한다. 사용자 설정·작업 데이터는 사용자 폴더, Python 엔진·모델은 선택 설치 경로에 둔다. 실행 파일 게시와 업로드는 Git 커밋·푸시와 별도 작업이다.

빌드·테스트·앱 실행 검증은 [작업 규칙](WorkingRules.md)과 해당 작업의 명시적 사용자 요청 범위를 따른다. 컴파일을 별도로 요청한 작업에서는 빌드만 실행하며 테스트·앱 실행으로 범위를 확대하지 않는다. 문서의 구현 설명은 실제 이미지 생성 성공의 보고가 아니다.

생성 환경의 생성 방식 메뉴는 `GenerationMethodView`, 공통 생성 지침 메뉴는 기존 `PromptSettingsView`를 사용하며 같은 `SettingsViewModel`의 실행 방식·지침·프리셋 편집 사본과 저장 명령을 유지한다. 모델·LoRA 관리는 세 번째 메뉴의 `ModelsView`에 둔다. 모델 관리 바로가기와 엔진 설치 후 이동은 같은 세 번째 메뉴로 연결한다. 설정의 언어·화면 설정·이미지 저장은 `GeneralSettingsView`, 엔진 설치·연결은 `EngineView`, 앱 업데이트는 `AppUpdateView`를 표시하고 MCP 연결은 기존 `McpViewModel`의 상태·명령을 사용한다. 자동 준비한 학습 데이터 정리는 엔진의 ComfyUI 탭에 둔다. 업데이트 후 재실행하면 설정의 앱 업데이트 탭으로 이동해 결과를 표시한다. 학습은 원격 변경의 이미지 선택·이름과 트리거·학습 설정 세 단계와 데이터 자동 준비를 유지한다. `SelectedEnvironmentTab`은 생성 환경의 하위 화면 선택을, `SelectedSettingsTab`은 설정의 탭 선택과 바로가기를 소유한다. MCP와 에셋 화면의 종료 대기는 기존 루트 종료 경계에 함께 연결한다.

## 앱 아이콘

같은 제품군의 둥근 사각 바탕·굵은 흰색 심벌·동일한 여백과 선 굵기를 사용한다. 배경은 보라색 #75578F이고 심벌은 이미지 프레임·산·작은 원으로 구성한다. 256 좌표에서 바탕은 8px 여백·240px 크기·55px 반경이며 주요 선은 24px이다. 모서리 바깥은 투명하고 그라데이션·제품명·제작자 표식을 넣지 않는다.

원본은 Eidolon.App/Assets/AppIcon.svg의 순수 벡터 도형이다. 같은 원본에서 .NET WPF로 1024px AppIcon.png와 16·20·24·32·40·48·64·96·128·256px PNG 프레임을 담은 AppIcon.ico를 생성한다. 실행 파일의 ApplicationIcon, 창의 ICO와 헤더의 PNG는 기존 리소스 경로를 유지한다. 이전 자산을 백업했으며 자산 제작 외 앱 빌드·테스트·실행·배포·커밋·푸시는 수행하지 않았다.
