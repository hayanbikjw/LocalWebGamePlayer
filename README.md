# Local Web Game Player

웹서버가 있어야 실행되는 웹 게임(Unity WebGL 빌드, LLM으로 만든 HTML 게임 등)을
파일이나 폴더만 지정해 바로 실행하는 Windows 앱입니다.

## 사용법

1. `LocalWebGamePlayer.exe`를 실행합니다.
2. 게임 폴더나 HTML 파일을 창에 끌어다 놓거나, **폴더 선택** / **HTML 파일 선택** 버튼을 누릅니다.
   실행 파일 아이콘 위에 끌어다 놓아도 됩니다.
3. 기본 브라우저에서 게임이 열립니다.
4. 게임 탭을 모두 닫으면 몇 초 뒤 앱이 입력 화면으로 돌아옵니다. **중지** 버튼으로도 끝낼 수 있습니다.

## 실행 파일을 찾는 규칙

| 입력 | 실행 대상 |
| --- | --- |
| HTML 파일 | 그 파일 (파일이 있는 폴더가 서버 루트) |
| `package.json`이 있는 폴더 | `dist/index.html` 또는 `build/index.html`이 있으면 우선 |
| 일반 폴더 | `index.html` → 하나뿐인 HTML → 여러 개면 선택 창 |
| HTML이 바로 없는 폴더 | 하위 3단계까지 `index.html` 검색 (`node_modules` 제외) |

압축 파일(zip)은 풀어서 지정해야 하고, 빌드하지 않은 TypeScript/JSX 프로젝트는 먼저 `npm run build`가 필요합니다.
Node.js 서버 같은 별도 백엔드가 필요한 게임은 지원하지 않습니다.

## 동작 방식

- 서버는 이 컴퓨터(`localhost`)에서만 접속할 수 있습니다.
- 포트는 폴더 경로로 정해지므로 같은 게임의 브라우저 저장 데이터가 유지됩니다.
  폴더를 옮기거나, 그 포트를 다른 프로그램이 쓰고 있으면 포트가 바뀌어 저장 데이터가 보이지 않습니다.
- Unity의 압축 빌드(`.br`, `.gz`)에 필요한 헤더를 붙여서 보냅니다.
- 탭 닫힘을 알기 위해 HTML 응답에 작은 스크립트를 삽입합니다. 원본 파일은 수정하지 않습니다.

## 빌드와 배포

개발에는 .NET 10 이상의 SDK가 필요합니다.

```powershell
dotnet test tests\LocalWebGamePlayer.Core.Tests
```

```powershell
.\publish.ps1
```

`publish\win-x64\LocalWebGamePlayer.exe`(약 33MB) 하나만 배포하면 됩니다. .NET과 Windows App Runtime을
포함하고 있어 따로 설치할 필요가 없습니다. ARM64용은 `.\publish.ps1 win-arm64`로 만듭니다.
처음 실행할 때는 내부 파일(약 63MB)을 `%TEMP%\.net`에 풀기 때문에 시작이 조금 느립니다.

### 배포본 크기

- 게시할 때 쓰지 않는 코드를 잘라냅니다(`PublishTrimmed`). 리플렉션에 의존하는 라이브러리를 추가하면
  Release 게시본에서만 오류가 날 수 있으니, 게시한 exe로 확인해 주세요.
- Windows App SDK의 언어 리소스는 한국어와 영어만 포함합니다.
- 시작 속도가 더 중요하면 `publish.ps1`의 `PublishReadyToRun`을 `true`로 바꿉니다(약 7MB 증가).

## 구성

- `src/LocalWebGamePlayer` — WinUI 3 화면, 기본 브라우저 실행
- `src/LocalWebGamePlayer.Core` — 경로 해석, 웹서버(Kestrel), 탭 닫힘 감지
- `tests/LocalWebGamePlayer.Core.Tests` — Core 테스트
- `tools/make-icon.ps1` — 앱 아이콘(`src/LocalWebGamePlayer/Assets/AppIcon.ico`) 생성. 색이나 모양을 바꾼 뒤 다시 실행합니다.
