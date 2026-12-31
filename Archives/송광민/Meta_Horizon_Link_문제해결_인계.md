# Meta Horizon Link 충돌 진단 인계

2026-12-30 KST 기준 · Windows 11 PC · 미해결

## 새 대화에서 이어갈 작업

**목표는 기존 Windows 계정 `송광민`에서 Meta Horizon Link에 로그인해 메인 화면을 안정적으로 유지하고 Quest 3를 연결하는 것이다.** 같은 PC의 `VRtest` 계정에서는 같은 Meta 계정으로 메인 화면까지 정상 진입했다. 헤드셋 연결과 Unity 컨트롤러 추적은 별도로 검증해야 한다. 이 문제는 새 대화에서 다루고 기존 대화는 Unity 개발용으로 사용한다.

현재 가장 유력한 원인은 **Meta 앱이 한글 프로필 아래의 `mobileconfig` 경로를 처리하는 도중 발생하는 문자 인코딩 오류**다. Windows 덤프에서 문자 변환 예외를 확인했고 같은 경로 문자열로 오류를 재현했다. Meta 내부 함수가 정확히 어떤 코드 페이지를 지정했는지는 확인하지 못했다.

**다음 후보는 Windows UTF-8 시스템 로캘 옵션을 이용한 비교 시험이다. 아직 적용하지 않았다.** 시스템 전체에 영향을 주며 재부팅이 필요하다. 사용자와 시험 시점을 정하고 변경 및 재부팅에 동의한 뒤 진행한다. 사용자가 게임이나 개발 작업을 진행 중일 수 있다.

## 증상과 비교 환경

| 항목 | 관찰 결과 |
|---|---|
| OS | Windows 11 IoT Enterprise LTSC, 빌드 26100, x64 |
| Meta Horizon Link | 설치 매니페스트 버전 `210.0.0.139.541`, 설치 위치 `C:\Program Files\Meta Horizon` |
| 기존 계정 | `C:\Users\송광민`에서 로그인 직후 “링크 서비스에 연결할 수 없습니다” 표시 |
| 비교 계정 | `C:\Users\VRtest`에서 같은 Meta 계정으로 정상 진입. 두 Windows 계정 모두 로컬 관리자 그룹에 속함 |
| 지역 설정 | 두 계정 모두 `ko-KR`. 분석 시 Windows 기본 ANSI 코드 페이지는 `949` |
| 런타임 | `OVRService`가 자동·실행 중이어도 자식 프로세스 `OVRServer_x64.exe`가 반복 종료되고 재시작됨 |
| 재현 조건 | Quest USB를 분리해도 발생. Unity를 실행하지 않아도 재현됨 |

기존 계정의 서비스 로그에는 `Switching app state to library pending` → `Library initialization callback completed`가 남고 다음 상태 전환이 기록되지 않았다. VRtest에서는 그다음 상태로 진행했다. **서비스 관리자의 ‘실행 중’ 표시만으로 성공을 판정하면 안 된다.**

## 핵심 증거

### 1. 덤프 170개를 로컬에서 분석한 결과

Meta Breakpad 160개와 Windows 10개를 분석했다. Windows 덤프 10개는 Meta 덤프와 프로세스 ID·스레드 ID 및 공통 호출 스택이 일치하므로, 중복을 제외하면 160건의 충돌이다.

| 자료 | 확인한 내용 |
|---|---|
| Breakpad 160개 | 모두 `OAF` 스레드, 최상위 기록 `0xc0000025`, `OVRServer_x64.exe+0x25fcae`. 예외 호출 프레임에서 아래 `mobileconfig` 경로 확인 |
| Windows 10개 | 모두 `std::system_error`의 오류 값과 해당 스레드의 `LastError`가 `1113`. 최종 종료는 `0xc0000409`, 매개변수 `7`(`FAST_FAIL_FATAL_APP_EXIT`), `OVRServer_x64.exe+0x46a2dd` |
| 공통 호출 경로 | 170개 모두 `OculusAppFramework.dll+0x14a198` → `OculusAppFramework.dll+0xcb2387` → `KERNELBASE!RaiseException` 구간이 일치 |

`1113`은 [ERROR_NO_UNICODE_TRANSLATION](https://learn.microsoft.com/en-us/windows/win32/debug/system-error-codes--1000-1299-)이다. 최종 종료 코드만으로 버퍼 손상을 단정할 수 없다. [Microsoft의 빠른 종료 코드 설명](https://devblogs.microsoft.com/oldnewthing/20190108-00/?p=100655)

덤프에 있던 경로를 아래에 표기했다. 실제 세션 식별자는 가렸고 구분자는 읽기 쉽게 통일했다.

```text
C:\Users\송광민\AppData\Roaming\Oculus\sessions\<세션 식별자>\mobileconfig\
```

### 2. 경로 문자열만 사용한 변환 시험

덤프에서 확인한 UTF-8 바이트를 [MultiByteToWideChar](https://learn.microsoft.com/en-us/windows/win32/api/stringapiset/nf-stringapiset-multibytetowidechar)에 `MB_ERR_INVALID_CHARS` 옵션으로 전달했다. 원본 파일이나 Windows 설정 변경 없이 수행했다.

| 시험 | Breakpad 160개에서의 결과 |
|---|---|
| UTF-8 경로를 CP949로 해석 | 모두 오류 1113 |
| 같은 경로를 UTF-8로 해석 | 모두 성공 |
| 사용자 이름 부분만 ASCII인 `VRtest`로 치환하고 CP949로 해석 | 모두 성공 |

이 시험은 원인 가설을 강하게 뒷받침한다. Meta의 비공개 디버그 심볼이 없어 실제 내부 호출 인수와 실패 문자열까지 확정할 수는 없다.

### 3. Process Monitor 기록과 정션 실험

- **세션 아래 `mobileconfig`** 접근은 기존 계정에서 0건, VRtest에서 434건이었다. VRtest에서 해당 디렉터리 열기에 성공했다. 기존 계정은 파일 시스템 호출 이전에 실패한 것으로 추정된다. 설치 폴더 안의 동명 경로는 집계에서 제외했다.
- **`sessions\_oaf\xanalytics`** 에서는 한글 사용자 이름이 깨진 경로로 접근한 사실을 확인했다. 기존 계정의 서버 6개에서 총 12건의 `PATH NOT FOUND`가 있었다.
- `xanalytics`만 정션으로 연결한 뒤에는 리디렉션 6건 모두 성공했지만 서버 3개 모두 같은 위치에서 충돌했다. 이 접근 실패를 해결해도 증상은 계속됐다.
- **정션 롤백 완료.** 정션과 시험용 빈 상위 폴더 6개를 제거했고 원본 및 하위 폴더 보존과 서비스 재시작을 확인했다. `mobileconfig`에 정션을 만든 적은 없다.

## 이미 수행한 조치

| 조치 | 결과와 현재 상태 |
|---|---|
| PC 재시작, Meta 앱 복구, 설치 파일 대조 | 증상 지속. 런타임·클라이언트·플랫폼 파일 257개가 설치 매니페스트와 일치 |
| USB 분리 | `WinUsb_Initialize` 오류는 사라졌으나 서버 충돌 지속 |
| 기존 계정의 `%APPDATA%\Oculus\sessions` 초기화 | 로그인 화면 복귀 후 재로그인 시 같은 충돌. 기존 `sessions_backup` 보존 |
| 기존 계정의 `%LOCALAPPDATA%\Oculus` 전체 백업 및 재생성 | 원본 3,062개 파일 보존. 초기화 이후에도 같은 오류 코드·위치에서 충돌 |
| 계정별 레지스트리 비교 | `HKCU\Software\Oculus VR, LLC\Oculus\Libraries`는 기존 계정에서 비어 있고 VRtest에는 기본 라이브러리 1개가 등록됨. 경로는 `C:\Program Files\Meta Horizon\Software` |
| VRtest 초기 설정 오류 `OVR88948175` | 라이브러리 위치 설정 단계에서 발생했다. 이후 사용자가 정상 실행을 확인했다. 기존 계정은 그 단계에 도달하기 전에 충돌한다. 계정 간 레지스트리 복사는 하지 않았다. |
| PC 소리 문제 | 기본 재생·통신 출력을 Oculus 가상 장치에서 Realtek 이어폰으로 변경했다. Link 서버 충돌과 별개다. |

## 다음 검증 순서

1. **기준선 확인.** 기존 계정에서 현재 Link 버전, 최근 서비스 로그와 Windows 응용 프로그램 오류 이벤트 1000을 확인한다. 업데이트가 있었다면 이전 주소 오프셋과 단순 비교하지 않는다. USB를 분리하고 Unity는 실행하지 않아도 된다.
2. **한 번에 설정 하나만 변경.** 기존 시스템 로캘과 UTF-8 체크 상태를 기록한다. 사용자가 동의하면 `제어판 → 국가 또는 지역 → 관리자 옵션 → 시스템 로캘 변경`에서 ‘Beta: 세계 언어 지원을 위해 Unicode UTF-8 사용’을 켜고, 작업을 저장한 다음 재부팅한다. 일부 기존 앱의 한글 표시·파일 처리가 달라질 수 있다. [Microsoft UTF-8 코드 페이지 안내](https://learn.microsoft.com/en-us/windows/apps/design/globalizing/use-utf8-code-page)
3. **같은 계정에서 재현.** 재부팅 후 새 프로세스에서 `GetACP()`로 기본값이 `65001`인지 확인한다. 터미널의 `chcp` 출력만으로 앱의 코드 페이지를 판단하지 않는다. Meta 앱이 코드 페이지를 직접 지정하면 결과가 다를 수 있다.
4. **성공 판정.** `송광민`에서 같은 Meta 계정으로 메인 화면에 진입하고, 서버 PID가 최소 2분간 유지되며 새 충돌·덤프가 없는지 확인한다. 필요하면 Process Monitor에서 `OVRServer_x64.exe`의 `\sessions\` 및 `\mobileconfig` 경로를 확인한다. 이후 Quest 연결을 별도로 시험한다.
5. **실패하거나 부작용이 생기면** 새 덤프의 예외 값과 경로를 비교한다. 사용자와 복원 시점을 정한 뒤 기록한 원래 UTF-8 옵션으로 되돌리고 재부팅한다. Windows 사용자 폴더 직접 변경, 계정 간 세션 복사, 동일한 정션 실험 반복은 피한다.

## 로컬 자료 위치

먼저 아래 폴더의 CSV를 확인한다. 원본 덤프와 PML에는 개인 경로 및 민감한 프로세스 정보가 포함될 수 있어 로컬에서 다룬다. 이 문서에는 세션 식별자와 인증 정보를 넣지 않았다.

```text
C:\Users\송광민\Downloads\ProcessMonitor\Link_20261230_1918\
```

| 파일 | 용도 |
|---|---|
| `OVR_Dump_Summary.csv` | 덤프 170개의 시각, PID, 스레드, 오류 값, 변환 시험 결과 |
| `Original.pml`, `VRtest.pml` | 기존 계정 및 사용자 전환 구간 원본. `VRtest.pml`에는 기존 계정 구간도 포함된다. 정상 VRtest 서버 PID는 당시 `15108`이었다. |
| `Junction.pml` | 정션 적용 당시 원본 |
| `Link_Path_Comparison.csv`, `Junction_Comparison.csv` | `xanalytics` 경로 접근 및 우회 전후 비교 |

아래 환경변수는 `송광민` 계정 기준이다. 로그와 덤프는 자동 순환될 수 있다.

```text
%LOCALAPPDATA%\Oculus\Service_*.txt
%LOCALAPPDATA%\Oculus\OVRServerBreakpad\
%LOCALAPPDATA%\Oculus_backup_20261230_191119\OVRServerBreakpad\
%LOCALAPPDATA%\CrashDumps\OVRServer_x64*.dmp
%APPDATA%\Oculus\sessions_backup\
C:\Users\송광민\Downloads\ProcessMonitor\procmonc64.exe
```

## Unity 개발과의 경계

원인 검증에는 Unity 프로젝트 수정이 필요하지 않다. 당장 VR 테스트가 필요하면 기존 계정에서 Windows VR용으로 빌드하고 `VRtest`에서 실행하는 방법이 있다. 조사 당시 기본 빌드에는 `Assets/TankPrototype/Scenes/VRControllerTest.unity`와 OpenXR 플러그인이 포함되지 않았다. 메인 화면 진입, 헤드셋 연결, Unity의 왼손 노란 큐브·오른손 빨간 큐브 추적은 각각 검증 상태가 다르다.
