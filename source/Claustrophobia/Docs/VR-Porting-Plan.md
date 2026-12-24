# Claustrophobia VR 이식 계획서

작성일: 2026-12-24 · 기준 환경: **Unity 6000.6.3f1** · URP `17.6.0` · Input System `1.20.0` · Photon Fusion

이 문서는 현재 PC(키보드·마우스) 기반으로 개발된 `Claustrophobia`를 **PC VR 전용 아키텍처**로 이식하기 위한 방향, 시스템별 재설계 범위, 단계별 작업 로드맵을 정리한다. 경로는 Unity 프로젝트 루트인 `source/Claustrophobia/`를 기준으로 한다.

---

## 1. 확정 방향

| 항목 | 결정 내용 | 비고 |
| --- | --- | --- |
| **타깃 플랫폼** | **PC VR (OpenXR, Windows 빌드)** | Quest Link / Air Link / SteamVR 등 PC 연결 환경. 기존 Windows 빌드와 `PC_Renderer` 기반 그래픽 품질 유지 |
| **입력 장치** | **VR 컨트롤러 전용** | 그립(장치/포탄 잡기), 트리거(발사·핑), 썸스틱(줌·보조), 햅틱 피드백 활용 |
| **PC 모드 공존 여부** | **병행하지 않음 (VR 전용 전환)** | `if (isVr)` 이중 분기와 UI 이중 관리를 제거해 구조 단순화 |
| **PC 완성본 보존** | **Git 브랜치/태그로 분리 보관** | VR 작업은 전용 브랜치에서 진행 |
| **헤드셋 없는 테스트** | **XRI `XR Device Simulator` 사용** | 별도 PC 게임 모드를 유지하지 않고, 에디터에서 VR 씬·입력 그대로 검증 |

> OpenXR + XR Interaction Toolkit(XRI) 기반으로 게임플레이 코드를 작성하므로, 향후 Meta Quest 단독(Android) 확장이 필요해지더라도 핵심 상호작용 코드는 대부분 재사용할 수 있다.

---

## 2. 현재 구조 분석: 유지할 코어 vs VR 교체 대상

현재 프로젝트는 **외부/내부 씬 분리**와 **제어 로직/입력 계층 분리**가 이미 되어 있어 VR 이식에 유리하다.

- **멀미에 유리한 공간 분리**: `TankInterior.unity`(또는 `TempInterior.unity`)가 `TankSceneLink`로 연결되는 독립 내부 공간이므로, 외부 전차가 지형에서 흔들려도 내부 승무원 카메라가 강제로 흔들리지 않는다.
- **로직/입력 분리**: 전차 행동·권한·네트워크 입력 조립은 `TankControl`이 소유하고, 키보드·마우스 해석은 `TankInput`에 분리되어 있다.

```mermaid
flowchart LR
    subgraph VR["VR 전용 교체 계층 (내부 씬)"]
        XRO["XR Origin (HMD + 양손 컨트롤러)"]
        Grab["XRI Grab / Socket / Ray"]
        VRBridge["VR 입력·장치 브리지"]
        XRO --> Grab --> VRBridge
    end

    subgraph Core["그대로 유지하는 코어 계층"]
        TC["TankControl / TankPingSync"]
        Phys["TankMotor · TankAim · TankGun"]
        Net["Photon Fusion (SessionJoinInit · NetworkInput)"]
        VRBridge --> TC --> Phys
        TC --> Net
    end

    subgraph Feed["외부 → 내부 피드백"]
        RT["RenderTexture 카메라 (Driver / Gunner / Minimap / Scope)"]
        Haptic["햅틱 · 오디오 · 반동"]
        Phys --> RT
        Phys --> Haptic
    end
```

### 계층별 유지·교체 범위

| 구분 | 대상 스크립트 / 씬 | VR 이식 방침 |
| --- | --- | --- |
| **유지 (재사용)** | `TankControl`, `TankMotor`, `TankAim`, `TankGun`, `TankProjectile`, `TankAI`, `Mission*`, `SessionJoinInit`, `TankCrewNetworkInput`, `TankCrewRegistry`, `TankPingSync`, `TankSceneLink` | 핵심 전차 물리·무기·임무·네트워크 계약은 그대로 유지. 필요 시 VR 입력용 경량 API만 보완 |
| **VR 전용 교체** | `CrewLook`, `CrewDebugView`, `TankInput`, `CrewInteract`, `CrewCarry`, `CrewInteractHud` | 마우스 회전·커서 잠금·시선 중앙 선택·Space 토글 제거 → HMD 트래킹 + XRI 양손 직접 조작으로 대체 |
| **구동 방향 반전** | `TankLever`, `TankJoystick`, `TankBreech` | 기존 "키 입력 → 시각적 기울임"에서 **"손으로 잡은 포즈 → 입력값 산출 → `TankControl` 전달"** 구조로 전환 |
| **VR 재설계** | `TankTestMode`, `CommanderSightTargeting`, `CommanderMapView`, `Lobby`, `Results` | 전차장 전체화면 카메라 전환 제거(잠망경 렌즈화), Screen Space UI 전체를 World Space + 컨트롤러 레이로 전환 |

---

## 3. 시스템별 VR 이식 설계

### 3.1 XR 기반 세팅 & `XR Origin` 착석 구조

1. **패키지 구성**: `XR Plug-in Management`, `OpenXR Plugin`, `XR Interaction Toolkit`(Starter Assets + `XR Device Simulator`) 설치. Windows 탭 OpenXR 및 주요 컨트롤러 Interaction Profile(Oculus Touch, Valve Index 등) 활성화.
2. **좌석 연동 (`CrewSeats` + `TankInterior`)**:
   - 기존 `CrewPlayer`의 단일 카메라/`yawPivot`/`pitchPivot` 구조를 `XR Origin` 기반 프리팹으로 교체한다. (고정 계층은 씬·프리팹에 직접 배치하고 런타임 생성을 피한다.)
   - `CrewSeats`가 좌석 앵커(`driver`, `gunner`, `commander`)로 이동할 때 `XR Origin`을 앵커에 맞추고, `TankInterior.SyncTurret()`이 포탑 회전 시 포수·전차장 앵커를 따라가게 유지한다.
   - **Seated Recenter**: 좌석 전환 직후 또는 컨트롤러 버튼 입력으로 현재 HMD 위치·정면을 좌석 기준점에 맞추는 보정 기능을 포함한다.
   - **이동/회전 로코모션 없음**: 전차 좌석 착석형 게임이므로 플레이어 텔레포트·연속 이동·스냅 턴은 비활성화(Stationary/Seated)한다.

### 3.2 역할별 장치 VR 조작 설계

| 역할 | 장치 / 컴포넌트 | VR 조작 설계 |
| --- | --- | --- |
| **조종수** | 좌·우 주행 레버 (`TankLever`), 운전 모니터 (`DriverScreen`) | 양손 그립으로 좌·우 레버를 직접 잡고 앞뒤로 밀고 당겨 `-1 ~ +1` 값을 `TankControl`에 전달. 운전 모니터는 기존 `DriverView` RenderTexture 유지 |
| **포수** | 조이스틱 (`TankJoystick`), 조준 모니터 (`GunnerSight`) | 손으로 조이스틱을 잡아 기울여 포탑 좌우·포신 상하 조준(`ApplyAim`), **잡은 손 트리거로 발사(`RequestFire`)**, **썸스틱 상하로 배율(줌) 조절**. 포수 모니터는 기존 `GunnerView` 유지 |
| **장전 (포수/전차장)** | 탄약고 (`TankAmmoRack`), 포탄 (`TankRound`), 포미 (`TankBreech`) | 손으로 탄약고에서 포탄을 직접 집어 들고, 열린 포미 입구 존에 가까이 대면 **소켓 스냅으로 삽입** → 포미 레버/도어를 손으로 잡아 폐쇄. 발포 후 반동·자동 개방 시 햅틱 피드백 제공 |
| **전차장** | 잠망경 (`scope`), 오른쪽 지도판 (`CommanderMapBoard`), 핑 (`TankPingSync`) | **전체 화면 외부 카메라 전환 제거.** 잠망경 렌즈(`CommanderScopeLens.shader` / `CommanderScopeView` RT)에 실시간 외부 영상을 띄우고, 양손 손잡이(또는 썸스틱)로 잠망경 회전 + 트리거 0.4초 홀드로 렌즈 중앙 조준점 적 핑(`TrySetTargetPing`). 지도판은 별도 전체화면 확대 대신 **실제 패널 위에서 컨트롤러 레이/포인터로 지면·적 핑 지정 및 해제** |

### 3.3 1인칭 손·하이라이트 및 멀티플레이 동기화

- **로컬 1인칭**: 기존 PC처럼 몸 전체를 숨기면 장치 거리감이 사라지므로, 양손 컨트롤러에 연동된 **1인칭 손 모델(또는 팔/상체 IK)**을 표시한다.
- **상호작용 피드백**: `CrewInteractHud`의 화면 중앙 레티클과 Space 안내 텍스트는 제거한다. 대신 손이 장치에 닿았을 때(Near Hover) 기존 `CrewOutline.shader` 하이라이트 + 짧은 컨트롤러 햅틱 진동으로 조작 가능 상태를 전달한다.
- **원격 승무원 동기화**:
  - 1차(필수): HMD의 좌석 기준 로컬 회전을 추출해 기존 `CrewLook`의 `yaw`/`pitch` RPC 경로에 그대로 연결하여 원격 `CrewHeadIK`를 유지한다.
  - 2차(선택): 필요 시 양손 로컬 포즈를 `TankCrewNetworkInput` 또는 경량 RPC로 확장해 원격 승무원의 손 움직임까지 동기화한다.

### 3.4 UI 전환 (`Lobby`, `Results`, 내부 HUD)

- `Screen Space - Overlay` 캔버스는 VR HMD에서 사용할 수 없으므로 모든 플레이어용 UI를 **World Space Canvas + XRI UI 레이 포인터**로 전환한다.
- **`Lobby.unity`**:
  - 방 목록 클릭·입장 및 방 생성 버튼을 World Space 패널로 구성한다.
  - 기존 `LobbyInput`의 텍스트 `InputField` 방 이름은 VR에서 물리 키보드 입력이 번거로우므로, **자동 방 코드 생성 / 프리셋 선택 / VR 가상 키보드** 중 하나로 단순화한다.
- **`Results.unity`**: 결과 화면 및 재시작/로비 복귀 버튼을 전방 World Space 패널로 배치한다.
- **`TankTestMode`**: F8 외부 3인칭·F7 후방 관찰은 개발 디버그 전용으로 격리하고, 일반 실행 시작 모드는 **내부 1인칭 고정**으로 둔다.

### 3.5 렌더링·셰이더·멀미·성능 체크포인트

- **스테레오(Single-Pass Instanced) 검증**:
  - [TankPingOutlineFeature.cs](../Assets/TankPrototype/Scripts/TankPingOutlineFeature.cs) (URP RenderGraph 패스)
  - `CrewOutline.shader`, `TankPingOutline.shader`, `CommanderScopeLens.shader`
  - 양쪽 눈에 어긋남이나 한쪽 눈 누락이 없는지 Phase 1에서 최우선 확인한다.
- **다중 RenderTexture 카메라 관리**:
  - `DriverView`, `GunnerView`, `CarentanMinimap`, `CommanderScopeView`가 모두 동시에 최고 주사율로 렌더링되면 VR 90Hz 프레임 예산에 부담이 될 수 있다.
  - **현재 앉아있는 좌석에서 보이지 않는 모니터 카메라는 비활성화하거나 갱신 주기를 낮추는 방식**으로 비용을 통제한다.
- **GC 및 할당 규칙 준수**: `AGENTS.md` 기준에 따라 `Update`/`FixedUpdate`의 VR 포즈 계산·레버 각도 산출·레이캐스트 경로에서 불필요한 `GC.Alloc`이 발생하지 않도록 `NonAlloc` API와 캐시된 참조를 사용한다.
- **포탑 회전 멀미 확인**: `TankInterior.SyncTurret()` 회전 시 실제 HMD를 쓰고 멀미 강도를 측정한다. 불편함이 크면 회전 속도 조정 또는 회전 중 미세 비네트 옵션을 추가한다.

---

## 4. 단계별 이식 로드맵

기존 기능과 에셋 GUID를 보존하면서, 매 단계마다 실제로 HMD(또는 `XR Device Simulator`)로 확인 가능한 단위로 진행한다.

### Phase 0 · 준비 및 기준선 고정
- [ ] 현재 PC 버전 상태를 Git 태그/브랜치로 고정하고 VR 작업 브랜치 생성
- [ ] 내부 씬 기준 정리 (`TankInterior.unity` vs `TempInterior.unity` 중 VR 적용 대상 단일화)
- [ ] 오픈 이슈(아래 5장) 확정

### Phase 1 · XR 기반 세팅 & 내부 착석 검증
- [ ] OpenXR + XR Interaction Toolkit + `XR Device Simulator` 설치 및 Windows OpenXR 설정
- [ ] `XR Origin` 착석 프리팹 구성 및 `CrewSeats` 좌석 앵커·`SyncTurret` 연동
- [ ] Seated Recenter 구현
- [ ] **완료 기준**: HMD를 쓰고 세 좌석에 앉아 스케일·팔 닿는 거리·눈높이·프레임레이트(72~90Hz) 및 `TankPingOutlineFeature`/커스텀 셰이더 양안 정합 확인

### Phase 2 · 핵심 장치 VR 조작 구현
- [ ] `TankLever` 양손 그립 조작 → `TankControl` 주행 연결
- [ ] `TankJoystick` 그립 기울기 + 트리거 발사 + 썸스틱 줌 → `TankControl` / `GunnerSight` 연결
- [ ] `TankAmmoRack` → 손으로 포탄 집기 → `TankBreech` 스냅 삽입 → 포미 폐쇄 연결
- [ ] 장치 Hover 하이라이트 및 기본 햅틱 피드백 연결
- [ ] **완료 기준**: VR 컨트롤러만으로 주행·조준·줌·장전·사격 전체 루프 완주 및 반복 경로 `GC.Alloc` 점검

### Phase 3 · 전차장 잠망경·지도 & 전체 UI 전환
- [ ] 전차장 잠망경 렌즈(`CommanderScopeView`) + 손잡이/스틱 회전 + 트리거 홀드 적 핑 구현 (전체화면 카메라 전환 제거)
- [ ] 오른쪽 지도판(`CommanderMapBoard`) VR 레이/포인터 핑 지정 및 해제 구현
- [ ] `Lobby.unity` / `Results.unity` World Space UI 및 VR 레이 인터랙션 전환
- [ ] 내부 `InteractionHUD` 제거/대체 및 시작 모드 내부 고정
- [ ] **완료 기준**: 로비 입장 → 카랑탕 임무 수행(3개 역할 전체) → 결과 화면까지 마우스·키보드 없이 VR 단독 완주

### Phase 4 · 멀티플레이 동기화 & 폴리싱
- [ ] HMD 로컬 회전 → 기존 `CrewLook` 원격 머리 동기화 연결 (+ 필요 시 손 포즈 동기화)
- [ ] 3인 멀티플레이(실기 VR + `XR Device Simulator`) 역할별 권한·핑·장전·사격 회귀 검증
- [ ] 발포 반동·충돌·장치 조작 햅틱 튜닝, 포탑 회전 멀미 점검, 좌석별 RT 카메라 최적화
- [ ] **완료 기준**: Windows VR Player 빌드(`BuildFile/Claustrophobia.exe`)에서 3인 멀티플레이 완주 및 프레임·오류 0건 확인

---

## 5. 구현 착수 전 확정할 세부 항목 (오픈 이슈)

Phase 1~2 착수 전에 아래 4가지를 짧게 정해두면 재작업을 줄일 수 있다.

1. **주행 레버 해제 정책**: 조종수가 레버에서 손을 놓았을 때 **현재 기어(속도)를 유지**할지(기존 PC 방식과 동일), **자동으로 중립 복귀**할지.
2. **포수 조이스틱 정밀도**: 손잡이 기울기만으로 조준할지, 잡은 상태에서 **컨트롤러 썸스틱 미세 조준**을 보조로 허용할지.
3. **로비 방 이름 입력**: `Lobby.unity`의 방 생성 시 **자동 방 코드(예: 4자리 숫자) / 프리셋 버튼 / VR 가상 키보드** 중 어떤 방식을 쓸지.
4. **내부 기준 씬**: 현재 `TankInterior.unity`와 `TempInterior.unity` 중 어느 씬을 VR 이식의 기준 씬으로 삼을지.
