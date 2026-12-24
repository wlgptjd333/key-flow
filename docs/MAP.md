# 5분 지도 (KeyFlow)

처음 온 사람(사람이든 AI 에이전트든)이 5분 안에 "어디에 무엇이 있고, 무엇을 고치려면 어디를 열어야 하는지" 알게 하는 문서입니다.
규칙은 [AGENTS.md](../AGENTS.md), 기능과 스크립트 문법은 [README.md](../README.md), 정한 것은 [decisions.md](decisions.md). 이 문서와 코드가 다르면 코드가 맞습니다.

## 1. 한 문장

Windows 키보드 · 마우스 매크로 도구. WinForms + .NET Framework 4.x, 설치 없는 `KeyFlow.exe` 하나. 매크로는 사람이 읽고 고칠 수 있는 짧은 스크립트(`press`, `wait`, `click`, `loop`, `if`)입니다.

```
F8 녹화 ─► 키 · 마우스 훅 (MainForm.Input) ─► 스크립트 글자 ─► 편집기 (MainForm.Editor)
F6 시작 ─► ScriptParser.Parse (Core/Script) ─► 실행 스레드 (MainForm.Runner)
                                                 ├─ 입력 보내기  Core/Output: FgOut(활성 창) · BgOut(고른 창, 일반 프로그램만)
                                                 ├─ 화면 인식    Core/Vision: 캡처 · 이미지 찾기 · 색 비교
                                                 └─ Win32 호출   Core/Native: SendInput, 훅, 창
저장 ─► Core/StoreFile ─► 실행 파일 옆 KeyFlow.json (+ images\ 캡처 이미지)
```

## 2. 폴더

| 경로 | 무엇 |
|---|---|
| `src/Program.cs` | 시작점. 한 번만 켜지게(뮤텍스) 하고 `MainForm`을 띄움 |
| `src/Core/` | 화면과 분리된 엔진. 테스트 대상 |
| `src/UI/` | 창. `MainForm`을 역할별 partial class 파일로 나눔 |
| `tests/` | 테스트 (Core만 묶어 별도 exe로 빌드). 편집기는 `EditorTests.cs` |
| `build.ps1` | Windows 기본 `csc.exe`로 빌드 · 테스트 |
| `.github/workflows/build.yml` | push · PR마다 빌드 + 테스트, `v*` 태그면 릴리즈에 exe 첨부. 릴리즈 노트는 `.github/release-notes.md` |
| `assets/` | 아이콘, 로고, 스크린샷. `tools/make-icon.ps1`이 아이콘을 만듦 |
| `docs/` | 이 지도, 결정 기록, 게임 백그라운드 입력이 안 되는 이유(`BACKGROUND.md`) |

## 3. 파일별 역할

| 파일 | 하는 일 |
|---|---|
| `Core/Script.cs` | 스크립트 → 명령(`Cmd`) 목록. 문법 오류 줄 번호, 키 이름 정규화(`Canon`), 쓰인 이미지 모으기 |
| `Core/Editing.cs` | 편집기 동작(화면과 분리): 주석 토글, 들여쓰기, 줄 복제 · 이동 · 삭제, Enter 자동 들여쓰기, 찾기 · 바꾸기, 되돌리기 기록(`EditHistory`), 문법 색(`Highlighter`), 편집기 단축키 목록(`EditorKeys`) |
| `Core/Keys.cs` | 키 이름 ↔ 가상 키 코드(`KeyNames`), 단축키(`Hotkey`) |
| `Core/Models.cs` | 저장되는 모양: `Macro`, `Store`(매크로 목록 + 설정) |
| `Core/StoreFile.cs` | JSON 읽기 · 쓰기. 임시 파일에 쓴 뒤 바꿔치기, 깨진 파일은 `.broken-날짜`로 백업 |
| `Core/Output.cs` | 입력 보내기: `FgOut`(SendInput) · `BgOut`(창 메시지). 누른 채 기다리기(`HeldWait`) |
| `Core/WinFrame.cs` | `window` 줄: 좌표를 찍을 때의 창 자리 → 지금 창 자리로 옮기기 |
| `Core/Vision.cs` | 화면 · 창 캡처, 이미지 찾기, 색 비교 |
| `Core/Native.cs` | Win32 선언 모음 |
| `UI/MainForm.cs` | 창 배치, 버튼, 메뉴 |
| `UI/MainForm.Input.cs` | 전역 키보드 · 마우스 훅, 녹화, 단축키 |
| `UI/MainForm.Runner.cs` | 실행 · 정지, 반복, 명령 하나씩 실행(`Exec`), 이미지 · 색 조건 |
| `UI/MainForm.Editor.cs` | 스크립트 편집기, 키 일괄 바꾸기 |
| `UI/MainForm.Code.cs` | IDE 같은 편집: 단축키 처리(`ProcessCmdKey`), 찾기 바, 문법 색 칠하기, 되돌리기, 오른쪽 클릭 메뉴, 편집기 단축키 설정 창 |
| `UI/MainForm.Storage.cs` | 불러오기 · 저장, 매크로 관리 창(여러 개 삭제, Ctrl+Z, 순서 · 이름) |
| `UI/MainForm.Settings.cs` | 설정 창 |
| `UI/MainForm.Targets.cs` | 입력 보낼 곳(전체 / 프로그램 선택), 다른 창이면 자동 일시정지 |
| `UI/Toast.cs` | 다른 창을 쓰는 동안 화면 위에 잠깐 뜨는 알림 (`Notify`, `Flash`) |
| `UI/SnipForm.cs` | 화면 일부 드래그해서 이미지 저장 |
| `UI/Gutter.cs`, `UI/UiModels.cs` | 편집기 줄 번호, 목록 항목 모델 |

## 4. 무엇을 고치려면 어디를

| 하고 싶은 것 | 열 파일 |
|---|---|
| 새 스크립트 명령 | `Core/Script.cs`(해석) + `UI/MainForm.Runner.cs`의 `Exec`(실행) + `tests/Tests.cs` + README 명령 표 |
| 키 이름 추가 | `Core/Keys.cs` |
| 편집기 단축키 · 동작 추가 | `Core/Editing.cs`(`EditorKeys.All` + 동작) → `UI/MainForm.Code.cs`의 `RunAction` + `tests/EditorTests.cs` |
| 녹화 결과가 이상함 | `UI/MainForm.Input.cs` |
| 클릭 · 키 입력이 게임에서 안 먹음 | `Core/Output.cs`, `Core/Native.cs` (게임 백그라운드 입력은 원래 불가: `docs/BACKGROUND.md`) |
| 이미지 · 색 인식 | `Core/Vision.cs`, `UI/MainForm.Runner.cs`의 `FindImage` · `Check` |
| 저장 형식 | `Core/Models.cs`, `Core/StoreFile.cs` (사용자의 `KeyFlow.json`이 계속 읽혀야 함) |
| 버전 | `src/Properties/AssemblyInfo.cs` + `.github/release-notes.md` |

## 5. 빌드 · 확인

```powershell
.\build.ps1              # dist\KeyFlow.exe
.\build.ps1 -Test        # 빌드 + 테스트 (실제 입력 테스트 포함, 쓰는 중이 아닐 때만)
.\build.ps1 -Test -CI    # 화면 없는 테스트만
```

C# 5 문법까지만 됩니다(`$"..."`, `?.`, `=>` 멤버 금지). 클라우드 컨테이너에는 .NET이 없어서 빌드는 CI나 사용자 PC에서 합니다. PC에 설치할 때의 순서와 주의는 [AGENTS.md](../AGENTS.md).
