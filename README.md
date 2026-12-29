# Eidolon

**한국어** | [English](README.en.md)

**Eidolon은 프롬프트로 이미지를 생성·편집하고 게임 에셋과 LoRA를 만드는 데스크톱 앱입니다.**

ComfyUI와 설치된 Codex 중 생성 방식을 선택하고, 공통 생성 지침부터 결과 관리·다면도 제작까지 같은 작업 흐름에서 진행합니다.

## 다운로드

| 운영체제 | 다운로드 |
|---|---|
| Windows x64 | [Eidolon-v1.0.14-win-x64.exe](https://github.com/EomTaeWook/Eidolon/releases/download/v1.0.14/Eidolon-v1.0.14-win-x64.exe) |
| macOS 14+ · Apple Silicon | [Eidolon-v1.0.14-osx-arm64.app.zip](https://github.com/EomTaeWook/Eidolon/releases/download/v1.0.14/Eidolon-v1.0.14-osx-arm64.app.zip) |
| macOS 14+ · Intel | [Eidolon-v1.0.14-osx-x64.app.zip](https://github.com/EomTaeWook/Eidolon/releases/download/v1.0.14/Eidolon-v1.0.14-osx-x64.app.zip) |

[릴리스 정보](https://github.com/EomTaeWook/Eidolon/releases/tag/v1.0.14)

Windows는 단일 `.exe`를 실행하세요. 맥은 ZIP을 풀고 `Eidolon.app`을 쓰기 가능한 Applications 폴더로 옮긴 뒤 Finder에서 실행하세요. 별도 .NET 설치는 필요 없습니다. 맥 배포는 ad-hoc 서명이며 Apple 공증이 없어 최초 실행 시 시스템 설정의 개인정보 보호 및 보안에서 허용이 필요할 수 있습니다.

맥에서는 설치·로그인한 Codex 또는 외부 ComfyUI 서버를 사용합니다. 로컬 ComfyUI·학습·프롬프트 변환기 설치는 Windows x64 전용입니다. 두 운영체제 모두 시작 시 업데이트를 한 번 조회하며, 앱 안에서 **업데이트 후 재시작**을 누르면 다운로드·검증·정상 종료·교체·재시작을 이어갑니다.

## 실제 사용 화면

### 이미지 생성

![Eidolon에서 프롬프트와 옵션을 입력하는 이미지 생성 화면](Docs/images/readme-generation.png)

프롬프트와 생성 옵션을 입력합니다. 완성된 이미지는 **생성 결과**에서 확인합니다.

### 결과 갤러리

![결과 갤러리](Docs/images/readme-results.png)

갤러리에서 결과를 선택해 원본 이미지와 생성 조건을 확인합니다.

### 다면도 제작

![Eidolon에서 망원경 참고 사진으로 만든 네 방향 이미지](Docs/images/readme-asset-creation.png)

망원경 사진 한 장으로 생성한 정면·좌측·우측·후면 다면도입니다.

### 3D 모델링

![망원경 3D 모델과 참고 사진을 함께 보여 주는 Eidolon 모델링 화면](Docs/images/modeling.png)

완성된 3D 모델과 참고 이미지를 함께 확인합니다. 결과를 Eidolon 3D 프로젝트 또는 GLB로 저장하고 프로젝트를 이어서 수정할 수 있습니다.

### LoRA 학습 준비

![Eidolon LoRA 학습의 입력 준비 화면](Docs/images/readme-training.png)

생성한 숲길 이미지를 흰색 배경 그룹에 추가한 LoRA 학습 준비 화면입니다. 학습은 시작하지 않았습니다.

## 핵심 경험

- **프롬프트 중심 생성**: 만들고 싶은 대상을 설명하고 참고 이미지를 선택적으로 추가합니다.
- **공통 스타일 적용**: 생성 지침·제외할 요소와 프리셋을 저장해 생성과 편집에 함께 사용합니다.
- **결과에서 다음 작업으로**: 생성 조건을 확인하고 프롬프트 재사용·편집·학습·에셋 제작으로 이어갑니다.
- **게임 에셋 제작**: 기준 이미지로 정면·우측·좌측·후면 다면도를 만들고 비교·내보냅니다.
- **내 이미지로 학습**: 이미지를 선택하면 학습 데이터를 자동 준비하고 완료된 LoRA를 생성에서 사용합니다.

## 주요 기능

- **로컬 영문 태그 변환**: 모델 설치 후 입력란 아래의 작은 변환 버튼으로 한글·영어 입력을 정리하고 같은 입력란에서 확인·수정
- **이미지 생성·편집**: ComfyUI 또는 Codex, 참고 이미지 생성, 원본 이미지 편집, 투명 배경
- **생성 결과**: 일반 이미지·다면도 필터, 다면도 묶음과 방향별 미리보기, 생성 조건 조회와 재사용, 개별 이미지 내보내기와 선택 삭제
- **다면도**: 4방향 생성, 개별 재생성·교체, 미완성 이어 만들기, PNG·시트·좌표 JSON 내보내기
- **3D 모델링**: 이미지·다면도에서 모델 생성, 결과에 피드백해 새 버전으로 개선, 기존 3D 프로젝트 수정, 3D 미리보기, 삼각형 상한과 프로젝트·GLB·쿼드 OBJ 저장
- **모델·LoRA**: safetensors 폴더 조회, SD 1.5·SDXL 계열 관리, LoRA 선택과 트리거 자동 적용
- **LoRA 학습**: 학습 데이터 자동 준비, 새 학습·이어 학습, 빠른 학습 설정, 취소와 예상 남은 시간
- **작업 관리**: 공용 대기열, Codex 이미지 요청 동시 실행, 실행 중 다음 요청 추가, 취소·대기 요청 비우기, 원본과 실행 로그 보존
- **설정·연결**: 한국어·영어, 라이트·블랙 테마, 저장 폴더, 외부 ComfyUI 서버와 MCP

다면도는 참고 이미지 기반 초안입니다. 생성된 외형·시점은 사용 목적에 맞게 검토하세요. Windows x64와 macOS(Apple Silicon·Intel)용 배포 파일을 제공합니다.

## 실행

### 배포 파일 실행

1. Windows는 릴리스 EXE를 실행합니다. macOS는 ZIP을 풀고 `Eidolon.app`을 응용 프로그램 폴더로 옮겨 실행합니다.
2. **생성 환경 → 생성 방식**에서 ComfyUI 또는 Codex를 선택합니다.
3. Codex는 설치된 Codex에서 먼저 로그인합니다. 실행 모델은 가져온 목록에서 선택하며 기본 모델 항목은 CLI 기본값을 사용합니다. 추론 레벨은 모델이 지원하는 항목에서 고를 수 있고, 함께 실행할 작업 수도 정할 수 있습니다. 앱이 실행 파일을 찾지 못하면 Windows에서는 `codex.exe`, macOS에서는 `codex` 파일을 선택하세요.
4. ComfyUI는 **설정 → 엔진 → ComfyUI**에서 준비합니다. **생성 환경 → 모델·LoRA**에서 모델을 설치하거나 모델 폴더·LoRA 폴더에 `.safetensors` 파일을 넣고 새로고침합니다.
5. **생성 환경 → 공통 생성 지침**에서 지침·제외할 요소와 프리셋을 정한 뒤 **생성 환경 저장**을 누릅니다. **이미지 생성**에서 설명을 입력해 요청을 추가하세요.

설정과 작업 데이터는 Windows에서 `%LOCALAPPDATA%\Eidolon`, macOS에서 `~/Library/Application Support/Eidolon`에 저장합니다. 앱을 업데이트해도 이 데이터는 유지됩니다.

**설정 → 앱 업데이트**에서 현재 버전과 새 정식 버전을 확인하세요. **업데이트 후 재시작**을 누르면 Windows x64 또는 사용 중인 macOS 아키텍처에 맞는 공식 배포본을 내려받아 검증하고, 앱이 정상 종료된 뒤 교체합니다. 개발 실행에서는 자동 설치를 지원하지 않습니다. 자세한 조건은 [앱 업데이트 안내](Docs/ApplicationUpdate.md)를 참고하세요.

### 이미지와 에셋 작업

**이미지 편집**은 원본과 수정 설명을 받아 결과를 새 이미지로 저장합니다. **생성 결과**에서는 프롬프트 재사용·편집·학습으로 이어가거나 큰 이미지를 우클릭해 에셋 제작 입력을 가져옵니다.

**에셋 제작**에서는 정면·우측·좌측·후면 다면도를 만듭니다. 미리보기는 생성 원본을 표시하고 내보내기는 공통 출력 크기에 맞춥니다. 묶음 삭제는 제작 기록과 내부 작업 파일을 지우며 생성 PNG·프롬프트 JSON·내보낸 파일은 보존합니다.

**LoRA 학습**은 이미지 선택, 이름·트리거 확인, 학습 설정 순서로 진행합니다. 로컬 ComfyUI 환경·기반 모델과 NVIDIA GPU가 필요하며 완료된 LoRA의 트리거는 생성 시 자동 적용합니다. Codex 생성에는 로컬 모델·LoRA·시드·변경 강도를 적용하지 않습니다.

단계별 안내, 저장 위치와 문제 해결은 [사용법](Docs/Usage.md), 제작·내보내기 계약은 [에셋 제작](Docs/AssetCreation.md)에 정리했습니다.

### 3D 모델링

1. 설치된 Codex CLI에 로그인합니다. 3D 모델링 엔진은 Eidolon에 내장되어 있습니다. 모델링은 생성 환경에서 저장한 GPT 실행 모델을 사용합니다.
2. **3D 모델링**에서 참고 이미지 한 장이나 다면도를 선택합니다. 기존 모델을 고칠 때는 .eidolon3d 프로젝트를 열고 바꿀 내용을 입력하거나, 결과에서 **이 모델 이어서 수정**을 선택합니다.
3. 작업을 추가한 뒤 3D 미리보기와 실제 삼각형 수를 확인하고 3D 프로젝트 또는 GLB를 저장합니다. **면 종류**에서 쿼드를 고르면 사각형 면을 담은 OBJ도 저장할 수 있습니다. 수정 작업은 원본을 보존합니다.
4. 고칠 점이 있으면 결과 아래에 적고 **피드백 반영**을 누릅니다. 참고 이미지와 이전 피드백을 이어받아 새 버전을 만들며, **결과 버전**에서 이전 버전과 비교할 수 있습니다.

**아스트라 렌더 검토**를 사용하려면 생성 환경에서 `gpt-6.3-astra`를 직접 선택하세요. 여섯 방향의 렌더를 비교하며 최대 두 번 수정하고, 개선이 확인된 결과를 저장합니다. 초안까지 Codex를 최대 다섯 번 호출하고 초안에 고칠 오류가 있으면 한 번 더 호출하므로 작업 시간과 사용량이 늘어날 수 있습니다. 초안은 검토가 끝나기 전에 먼저 표시하며, **자동 검토**에서 횟수를 줄이거나 끌 수 있습니다.

**모델링 노하우 (`ModelingNotes`)**: 반복해서 쓰는 모델링 방법을 Markdown으로 적어 두면 새 작업에서 참고합니다. **설정 → 엔진**의 설치 경로가 `D:\AI`라면 `D:\AI\ModelingNotes\표면디테일.md`처럼 폴더 바로 아래에 UTF-8 `.md` 파일을 넣으세요. 예를 들어 “눈과 입은 머리 표면을 따라 붙이고, 옆에서 들뜨지 않는지 확인한다”라고 적을 수 있습니다. 앱과 MCP에서 다음 작업부터 적용되며, 문서는 사용자가 직접 작성하고 관리합니다.

입력 방향과 삼각형 상한, 결과 저장 위치는 [3D 모델링 안내](Docs/Modeling.md)를 참고하세요.

### 소스에서 실행

개발 실행에는 .NET 10 SDK와 Git이 필요합니다. 내려받은 저장소의 루트에서 `Mcp.Core` 서브모듈을 준비한 뒤 실행하세요.

```powershell
git submodule update --init --recursive
dotnet run --project Eidolon.App/Eidolon.App.csproj
```

## MCP 연결

앱 초기화가 끝나면 MCP 서버가 자동으로 시작됩니다. `http://127.0.0.1:8190/mcp`를 MCP 클라이언트에 등록하고 **설정 → MCP 연결**에서 서버 상태 확인과 수동 정지·시작을 할 수 있습니다. 이미지 생성·편집과 결과 조회, 에셋 제작·3D 모델링·LoRA 학습도 UI와 같은 작업 큐를 사용합니다. 모델링은 `eidolon_model_3d`로 접수하고 `eidolon_get_modeling_result`에서 결과를 조회합니다. 학습은 흰색·검정색 배경별 이미지나 폴더의 절대 경로를 직접 받아 LoRA 하나를 만듭니다. 요청별 생성 지침은 저장 설정을 변경하지 않습니다. 호출 예시와 연결 안내는 [MCP 사용법](Docs/Mcp.md)을 참고하세요.

## 기술 방향

- **언어·런타임**: C# / .NET 10
- **현재 배포 플랫폼**: Windows x64, macOS Apple Silicon·Intel
- **UI**: Avalonia
- **생성 방식**: ComfyUI 또는 설치된 Codex

프로젝트 구조와 저장 책임은 [아키텍처](Docs/EidolonArchitecture.md), 개발 문서는 [Docs](Docs/README.md), 변경 기준은 [작업 규칙](Docs/WorkingRules.md)에 정리했습니다.

## 데이터 생성과 배포

문자열 원본은 `Excel/String.xlsx`입니다. ExcelToJson과 JsonToCSharp로 런타임 데이터와 C# 템플릿을 생성합니다. Debug 실행은 출력 폴더의 JSON을 먼저 읽고 Release 배포는 EXE에 포함한 JSON을 사용합니다. 절차는 [문자열 데이터 변환](Docs/StringData.md)을 따릅니다.

Windows x64 자체 포함 단일 EXE는 다음 명령으로 만듭니다.

```powershell
dotnet publish Eidolon.App/Eidolon.App.csproj -p:PublishProfile=WindowsX64 -o artifacts\win-x64 -m:1 /p:UseSharedCompilation=false
```

런타임과 UI·문자열·고지 리소스는 배포 파일에 포함합니다. 생성·학습 엔진과 가중치는 선택한 설치 경로에 별도로 준비합니다. 로컬 모델과 생성 연결의 확인 범위는 [로컬 프롬프트 변환](Docs/PromptConversion.md), 이전 다면도 확인 범위는 [품질 검증 기록](Docs/AssetCreationQuality.md), 플랫폼별 배포 방법은 [릴리스 정책](Docs/ReleasePolicy.md), 버전별 변경 사항은 [릴리스 노트](Docs/Releases/)를 참고하세요.

## 라이선스

Eidolon은 [Eidolon Source License 1.0](LICENSE)을 적용하는 소스 공개형(source-available) 소프트웨어입니다.

독립 [MCP.Core](https://github.com/EomTaeWook/Mcp.Core) 서브모듈에는 별도의 [MIT 라이선스](https://github.com/EomTaeWook/Mcp.Core/blob/a5044a60769c2284bffa005100821cd19b4c212f/LICENSE)를 적용합니다.

- 개인·교육·회사 내부 업무와 상업용 게임·에셋 제작에 무료로 사용할 수 있습니다.
- 소스 수정과 무료 재배포는 라이선스·저작권 고지를 유지하고 주요 변경 내용을 표시하는 조건으로 허용합니다.
- Eidolon 자체와 이를 상당 부분 기반으로 한 수정·재포장·개명 앱의 판매·유료 배포는 저작권자의 별도 서면 허가가 필요합니다.
- 생성 이미지·스프라이트·시트·학습한 LoRA 등 사용자 결과물에는 앱 판매 제한을 적용하지 않습니다. 사용한 모델·서비스·입력 자료의 조건과 제3자 권리는 별도로 따라야 합니다.

입력 자료와 결과물의 권리 확인, 사용·판매·배포와 관련 법령·이용조건 준수는 사용자 책임입니다. 개발자는 결과물의 적법성·권리 보유·비침해 등을 보증하지 않으며 법이 허용하는 범위에서 책임을 제한합니다. 법적으로 배제할 수 없는 책임은 유지됩니다. 정확한 조건은 [LICENSE](LICENSE)를 따릅니다.

## 외부 구성요소

UI는 Avalonia, 로컬 생성은 ComfyUI, 학습은 sd-scripts를 사용합니다. 기본 모델과 추가 가중치에는 각각의 배포 조건이 적용됩니다. 라이선스와 버전, 설치 시 전달하는 고지는 [외부 소프트웨어 고지](Docs/ThirdPartyNotices.md)를 참고하세요.
