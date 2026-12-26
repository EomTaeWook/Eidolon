# Eidolon 릴리스 정책

## 배포 파일

Windows x64는 자체 포함 단일 EXE로 배포한다. macOS ARM64와 Intel은 자체 포함 단일 실행 파일을 넣은 `Eidolon.app`을 ZIP으로 배포한다. 대상 플랫폼의 실행·업데이트 방법은 [앱 업데이트](ApplicationUpdate.md)를 따른다.

- 실행에 필요한 .NET 런타임, 라이브러리, 고정 데이터와 기본 설정을 포함한다. 사용자가 DLL이나 JSON을 따로 복사하거나 개발 폴더에서 실행할 필요가 없어야 한다. 필수 리소스는 기존 번들과 임베디드 로더를 사용한다.
- 플랫폼별 [게시 프로필](../Eidolon.App/Properties/PublishProfiles)은 `PublishSingleFile`, `SelfContained`, `IncludeNativeLibrariesForSelfExtract`를 켜고 전체 콘텐츠 추출과 트리밍을 기본으로 사용하지 않는다. 디버그 정보는 `DebugType=embedded`로 포함하며 PDB를 배포 파일에 따로 추가하지 않는다.
- GitHub 릴리스에는 플랫폼별 패키지 3개와 `SHA256SUMS.txt`만 첨부한다. 워크플로가 만드는 `source-commit.txt`는 게시 전 소스 대조에만 쓰고 첨부하지 않는다. 배포한 소스 커밋은 Git 태그로 확인한다.
- 사용자 설정, 작업 데이터와 로그는 기존 저장 경로에 둔다. 앱 실행 파일이나 번들 안에 기록하지 않는다. 라이선스·저작권 고지는 기존 내장 리소스와 [외부 소프트웨어 고지](ThirdPartyNotices.md)로 제공한다.
- 릴리스 설정을 맞추기 위해 일반 개발 실행이나 기존 사용자 환경을 바꾸지 않는다.

## 게시

- 실행 파일 생성과 게시는 사용자가 해당 릴리스에 대해 요청했을 때만 수행한다. 필요한 배포 빌드와 별도 테스트·앱 실행 검증은 구분하고 [검수, 커밋과 게시](WorkingRules.md#검수-커밋과-게시)의 범위를 지킨다.
- [배포 워크플로](../.github/workflows/release.yml)로 동일한 소스 커밋의 플랫폼별 파일을 만든다. 앱 버전·태그·소스 커밋·파일 이름·SHA-256을 게시할 파일에 맞춘다.
- 총괄이 릴리스 문서와 다운로드 링크를 관리한다. [버전별 릴리스 노트](Releases/)와 GitHub 게시문에 한국어·영어로 버전, 플랫폼·아키텍처별 실제 다운로드 링크, 실행 방법과 확인 범위를 적는다. 게시할 버전에 맞춰 [한국어 README](../README.md)와 [영어 README](../README.en.md)의 안내를 갱신한다.
- 이미 게시한 버전의 배포 파일을 덮어쓰지 않는다. 배포 형식이나 내용 변경은 새 버전으로 게시한다.
- 새 정식 릴리스의 공개 다운로드와 SHA-256을 확인한 뒤 이전 GitHub 릴리스에 업로드한 첨부 파일을 모두 삭제한다. 배포 실행 파일·앱 번들·체크섬을 정리하고, 릴리스 본문과 Git 태그는 배포 이력으로 보관한다.

## 게시 스크립트

[Scripts/Release](../Scripts/Release)의 스크립트로 패키지 대조, 게시와 이전 첨부 파일 정리를 한다. 버전별로 복사하거나 값을 고쳐 쓰지 않고 버전, 소스 커밋과 워크플로 실행 ID를 인자로 넘긴다. 결과와 내려받은 사본은 Git에서 제외된 `artifacts/release-<버전>`에 둔다.

Windows의 PowerShell 7에서 실행한다. GitHub CLI `gh`가 PATH에 있고 저장소에 쓸 수 있는 계정으로 로그인돼 있어야 한다. 실행 파일 경로와 로그인 정보는 스크립트에 넣지 않는다.

1. 이전 릴리스의 첨부 파일 목록과 사본을 저장한다. 이미 저장했으면 덮어쓰지 않고 GitHub의 현재 상태와 대조하며, 다르면 멈춘다.
2. 배포 워크플로가 성공하면 플랫폼별 패키지를 내려받아 소스 커밋, 앱 버전과 SHA-256을 대조한다.
3. 대조한 소스 커밋에 `v<버전>` 태그를 만들어 푸시한다.
4. 초안에 올린 파일을 대조한 뒤 최신 릴리스로 게시한다.
5. 로그인 없이 공개 파일을 내려받아 대조한다.
6. 이전 첨부 파일을 삭제한다. 저장한 목록과 GitHub의 현재 릴리스·첨부 파일을 양쪽으로 대조하고 사본도 확인해, 하나라도 다르면 아무것도 삭제하지 않고 멈춘다. 삭제가 중간에 끊기면 다시 실행해 이어 가며, 사라진 파일은 이 스크립트가 삭제된 것으로 기록한 것만 허용한다. `-WhatIf`를 붙이면 삭제할 파일만 보여 준다.

삭제 스크립트는 요청과 결과를 따로 기록한다. GitHub가 요청을 거절하면 실패로 기록하고 멈춘다. 연결이 끊기거나 서버 오류가 나면 파일이 남아 있는지 조회한다. 파일이 없으면 방금 보낸 요청으로 삭제된 것으로 보고 계속하며, 남아 있거나 확인할 수 없으면 멈춘다.

대조가 어긋나 멈추면 달라진 이유를 먼저 확인한다. 현재 상태를 새 기준으로 삼을 때만 목록, 사본과 삭제 기록이 함께 든 `artifacts/release-<버전>/previous` 폴더를 다른 곳으로 옮기고 1번부터 다시 저장한다.

```powershell
./Scripts/Release/Save-PreviousReleaseAssets.ps1 -Version <버전>
./Scripts/Release/Stage-VerifiedPackages.ps1 -Version <버전> -SourceCommit <소스 커밋> -RunId <실행 ID>
git tag v<버전> <소스 커밋>
git push origin refs/tags/v<버전>
./Scripts/Release/Publish-VerifiedRelease.ps1 -Version <버전>
./Scripts/Release/Verify-PublicDownloads.ps1 -Version <버전>
./Scripts/Release/Remove-PreviousReleaseAssets.ps1 -Version <버전>
```
