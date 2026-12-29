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

기존 기능과 에셋 GUID를 보존하면서, 매 세부 단계마다 실제로 HMD(또는 `XR Device Simulator`)로 확인 가능한 단위로 진행한다.

---

### Phase 0 · 준비 및 기준선 고정 (완료)
- [x] 현재 PC 버전 상태를 `main`(`91bea8f`) + 태그 `pc-final-2026-12-24`로 고정하고 `vr-port` 브랜치 생성 (`BuildFile/`은 `stash@{0}` 보관)
- [x] 내부 씬 기준 단일화 → **`TempInterior.unity`** 확정 (`Carentan.unity` 연결 기준)
- [x] Phase 1 범위 확정 → **기존 조작에는 개입하지 않고, 카메라(VR HMD 시점)만 우선 이식**

---

### Phase 1 · XR 기반 세팅 & VR 카메라(시점) 우선 이식
> **원칙**: 기존 전차 조작(`TankInput`, 레버·조이스틱·장전 등)은 건드리지 않고, **시점(카메라)만 VR 헤드셋으로 전환**하는 데 집중한다.

#### Phase 1-1 · XR 패키지 설치 및 PC OpenXR 활성화 (씬 미수정) (완료)
- **목표**: 컴파일 오류 없이 PC VR(OpenXR) 런타임으로 부팅되는 프로젝트 기반 구축.
- **작업**:
  - [x] 열린 Unity Editor(`6000.6.3f1`)의 프로젝트 경로(`source/Claustrophobia`) 확인
  - [x] Package Manager로 `XR Plug-in Management (4.7.0)`, `OpenXR Plugin (1.19.1)`, `XR Interaction Toolkit (3.7.0)` 설치 *(헤드셋 없는 테스트가 필요할 경우 XRI Samples의 `XR Device Simulator` 추가 임포트)*
  - [x] Windows 탭에서 `Initialize XR on Startup`, `OpenXR` 활성화, Render Mode = **Single Pass Instanced**, 주요 컨트롤러 Interaction Profile(Oculus Touch, Valve Index, Microsoft Motion, HTC Vive) 등록
  - [x] URP XR 리소스 연동 확인 ([UniversalRenderPipelineGlobalSettings.asset](../Assets/Settings/UniversalRenderPipelineGlobalSettings.asset)의 `UniversalRenderPipelineRuntimeXRResources` 정상 연결, [Windows.asset](../Assets/Settings/Build%20Profiles/Windows.asset) 빌드 프로파일은 전역 씬 목록 상속)
- **완료 기준**: 콘솔 컴파일 에러 0개, `status.sh pcvr` 기준 `setup: done`, `console: compile ok`.

#### Phase 1-2 · `CrewPlayer` 카메라 계층에 `XR Origin` + `TrackedPoseDriver` 구성
- **현재 구조** ([CrewPlayer.prefab](../Assets/TankPrototype/Prefabs/CrewPlayer.prefab)):
  ```text
  CrewPlayer (TankCrew, CrewSeats, CrewLook, CrewInteract, CrewDebugView, CrewCarry)
  ├─ Soldier_US / Soldier_Rig (CrewHeadIK, CrewHandIK)
  └─ LookPivot (0, 0, 0)
     └─ InteriorCamera (0, 0.65, 0, nearClip = 0.05)
  ```
- **목표 계층**:
  ```text
  CrewPlayer (XROrigin 추가, Tracking Origin Mode = Device)
  ├─ Soldier_US / Soldier_Rig
  └─ LookPivot (0, 0, 0)              ← 원격 아바타 회전 유지, 로컬 VR에서는 Identity 유지
     └─ Camera Offset (0, 0.65, 0)    ← 기존 눈높이 보존 + Recenter 보정 대상
        └─ InteriorCamera (0, 0, 0, TrackedPoseDriver 추가)
  ```
- **주의할 점**:
  - `Camera Offset` 없이 `InteriorCamera`에 `TrackedPoseDriver`를 바로 붙이면 로컬 위치가 `(0, 0, 0)`으로 덮어씌워져 눈높이가 65cm 낮아진다.
  - `CrewPlayer.prefab`은 Fusion 원격 아바타로도 공용되므로, 원격 인스턴스에서는 `XROrigin`과 `TrackedPoseDriver`를 반드시 비활성화해야 한다.
- **작업**:
  - [ ] `CrewPlayer.prefab`에 `XROrigin`(`Tracking Origin Mode = Device`), `Camera Offset(0, 0.65, 0)`, `InteriorCamera`의 `TrackedPoseDriver` 배치
  - [ ] 기존 직렬화 참조(`CrewInteract.view`, `CrewDebugView.playerView`, `CrewLook.view`) 유지 확인
- **완료 기준**: 프리팹 GUID 및 기존 참조 유실 0건, 컴파일 정상.

#### Phase 1-3 · `CrewLook` VR 시점 전환 & Seated Recenter 추가
- **목표**: 마우스 시선 회전·커서 잠금 충돌 제거, HMD 시점과 좌석·원격 머리 동기화 연결.
- **작업**:
  - [ ] [CrewLook.cs](../Assets/TankPrototype/Scripts/CrewLook.cs): 로컬 VR에서 `ReadLook(Mouse)` 및 `CaptureCursor()` 비활성화
  - [ ] `CrewLook.Spawned()`(원격 아바타)에서 `XROrigin`·`TrackedPoseDriver` 비활성화
  - [ ] `CrewLook.LateUpdate()` 원격 머리 RPC(`RPC_SetLook`)가 마우스 변수 대신 **HMD(`InteriorCamera`)의 좌석 기준 로컬 방향**에서 `yaw`/`pitch`를 읽도록 수정
  - [ ] Seated Recenter 구현: 좌석 전환(`CrewSeats.SeatApplied`) 직후 및 수동 키/버튼 입력 시 `Camera Offset`에 HMD 위치·수평 방향(Yaw)을 역보정해 좌석 정면·눈높이에 정렬
  - [ ] [TempInterior.unity](../Assets/TankPrototype/Scenes/TempInterior.unity)의 [TankTestMode.cs](../Assets/TankPrototype/Scripts/TankTestMode.cs) `startMode`를 `Interior(1)`로 전환 검토·적용
- **기존 조작 영향**: `TankInput`·`TankControl`·`CrewInteract`는 미수정. `CrewInteract`가 `view.transform.forward`를 쓰므로 고개로 장치를 바라보고 기존 키(`Space`, `1/2/3`, 주행·조준 키) 테스트가 그대로 동작한다.
- **완료 기준**: HMD 6DoF 시점 정상 동작, `1/2/3` 좌석 전환·Recenter 시 눈높이·정면 정렬, 마우스 커서 잠금 충돌 없음.

#### Phase 1-4 · 실기 착석·포탑 회전·스테레오 셰이더 검증
- **작업 (체크리스트)**:
  - [ ] 세 좌석(조종석·포수석·전차장석) 스케일, 눈높이(`0.65m`), 근접 클리핑(`nearClip = 0.05`) 확인
  - [ ] `TankInterior.SyncTurret()` 포탑 회전 시 포수·전차장 시점 추종 및 멀미 강도 확인
  - [ ] `DriverView`, `GunnerView`, `CommanderMapBoard` 모니터 가독성 확인
  - [ ] 양안(Single-Pass Instanced) 셰이더 정합 확인: [TankPingOutlineFeature.cs](../Assets/TankPrototype/Scripts/TankPingOutlineFeature.cs), `CrewOutline.shader`, `CommanderScopeLens.shader`
  - [ ] 프레임레이트(72~90Hz) 점검 *(참고: Screen Space Overlay인 `InteractionHUD`는 이 단계에서 HMD 미표시가 정상)*
- **완료 기준**: 치명적 스테레오 깨짐·클리핑·눈높이 오류 없음.

#### Phase 1-5 · 점검 결과 반영 & Phase 1 커밋
- **작업**:
  - [ ] 1-4에서 발견한 눈높이·클리핑·셰이더·시작모드 보정 사항 수정
  - [ ] `vr-port` 브랜치에 Phase 1 완료 커밋

---

### Phase 2 · 핵심 장치 VR 컨트롤러 조작 구현
> **원칙**: `TankControl`·`TankMotor`·`TankAim`·`TankGun`·Fusion 네트워크 계약은 그대로 두고, 양손 컨트롤러(Near Grab/Trigger)에서 생성한 입력을 기존 제어 API에 연결한다.

#### Phase 2-1 · 양손 컨트롤러 리그 & 1인칭 손·하이라이트 기반 구축
- **목표**: 좌석 안에서 양손 컨트롤러가 보이고, 역할에 맞는 `CrewDevice`에 손을 대면 하이라이트·햅틱이 반응하는 공통 기반 완성.
- **작업**:
  - [ ] `CrewPlayer.prefab`의 `Camera Offset` 하위에 `LeftHand` / `RightHand` 컨트롤러(TrackedPoseDriver + XRI `Near-Far Interactor` 중 Near/Direct + 1인칭 손 모델) 배치 *(원격 아바타 `Spawned()`에서는 비활성화)*
  - [ ] `CrewDevice` 역할 검증(`CanUse(crew)`)과 XRI Hover/Select를 연결하는 공통 VR 상호작용 브리지 작성 → 기존 `CrewDevice.SetHighlight(bool)` 및 짧은 컨트롤러 햅틱 연동
  - [ ] 기존 PC용 `TankInput`의 키보드 주행·조준·Space 선택 경로 비활성화(또는 VR 어댑터로 교체)
- **완료 기준**: 양손이 내부에 자연스럽게 표시되고, 현재 좌석 역할에 맞는 장치에만 Hover 아웃라인·햅틱 반응.

#### Phase 2-2 · 조종수 주행 레버 VR 조작 (`TankLever`)
- **목표**: 양손으로 좌·우 주행 레버를 직접 잡고 앞뒤로 밀고 당겨 전차 주행.
- **작업**:
  - [ ] 착수 전 **오픈 이슈 확정**: 레버 해제 시 기어 유지 vs 중립 복귀
  - [ ] [TankLever.cs](../Assets/TankPrototype/Scripts/TankLever.cs)에 VR 핸들 조작 어댑터 연결: 잡은 손 위치를 레버 피벗 기준 각도로 투영해 `-1 ~ +1` 값 산출 → `TankControl` 좌·우 레버 입력 API 전달
  - [ ] 데드존(중립 구간 스냅 + 틱 햅틱) 적용으로 정확한 정지·직진 조작감 확보
- **완료 기준**: 양손 레버 조작만으로 전진·후진·제자리 선회·정지 정상 동작 (네트워크 동기화 포함).

#### Phase 2-3 · 포수 조이스틱 직접 조작·발사·줌 (`TankJoystick`, `GunnerSight`)
- **목표**: 썸스틱 보조 없이 **손으로 조이스틱을 기울이는 직접 조작**으로 포탑·포신 조준, 트리거 발사, 썸스틱 줌 구현.
- **작업**:
  - [ ] [TankJoystick.cs](../Assets/TankPrototype/Scripts/TankJoystick.cs)에 VR 그립 어댑터 연결: 잡은 손의 로컬 위치/회전 편차를 `(-1..1, -1..1)` 조준 벡터로 변환 → `TankControl.ApplyAim(...)` 전달 (손을 놓으면 중립 복귀)
  - [ ] 조이스틱을 잡은 손의 **Trigger** 입력 → `TankControl.RequestFire(...)` 연결 + 발포 시 강한 햅틱 피드백
  - [ ] 조이스틱을 잡은 손의 **Thumbstick 상하** → `GunnerSight` 배율(FOV 15°~55°) 조절 연결
- **완료 기준**: 포수석에서 조이스틱 잡기 → 포탑/포신 조준 → 줌 조절 → 트리거 발사까지 VR 컨트롤러 단독 완주.

#### Phase 2-4 · 포탄 집기·장전·포미 폐쇄 (`TankAmmoRack`, `CrewCarry`, `TankBreech`)
- **목표**: 탄약고에서 손으로 포탄을 직접 꺼내 열린 포미에 밀어 넣고 닫는 물리적 장전 루프 구현.
- **작업**:
  - [ ] [TankAmmoRack.cs](../Assets/TankPrototype/Scripts/TankAmmoRack.cs): 손으로 탄약 슬롯을 Grab하면 기존 `TryUse` / `RequestTake` 경로로 포탄 발급·집기 시작
  - [ ] [CrewCarry.cs](../Assets/TankPrototype/Scripts/CrewCarry.cs): `holdPoint`를 고정 시선 앞 대신 **포탄을 잡은 손의 Attach Transform**에 연동 → 기존 `SamplePose(ref TankCrewNetworkInput)`를 그대로 활용해 네트워크 상에서도 손에 든 포탄 위치 자동 동기화
  - [ ] [TankBreech.cs](../Assets/TankPrototype/Scripts/TankBreech.cs): 열린 포미 입구에 소켓/근접 트리거 존 배치 → 손에 든 포탄을 가까이 대면 삽입 스냅 → 포미 핸들/블록을 손으로 잡아 폐쇄(또는 빈 약실 개방)
  - [ ] 포탄을 잘못 놓았을 때(장전 외 해제) 탄약고로 안전 복귀(`ReturnRound` / `TryStore`) 처리
- **완료 기준**: 탄약고 꺼내기 → 포미 삽입 → 포미 폐쇄 → 발사 → 반동·약실 개방 → 재장전 루프 단독 및 네트워크 검증 통과.

#### Phase 2-5 · 반복 경로 GC 할당 점검 & Phase 2 커밋
- **작업**:
  - [ ] 레버·조이스틱 각도 산출, Hover/Grab 콜백, `CrewCarry` 포즈 갱신의 `Update`/`FixedUpdate` 경로에서 `GC.Alloc` 0 확인 (`AGENTS.md` 기준)
  - [ ] `vr-port` 브랜치에 Phase 2 완료 커밋

---

### Phase 3 · 전차장 잠망경·지도 & 전체 UI의 VR 전환
> **원칙**: 전체 화면 카메라 전환과 Screen Space Overlay UI를 모두 제거하고, 전차 내부 다이에게틱 장치와 World Space UI로 통일한다.

#### Phase 3-1 · 전차장 잠망경 렌즈화 & 적 핑 ([CommanderSightTargeting.cs](../Assets/TankPrototype/Scripts/CommanderSightTargeting.cs), [TankTestMode.cs](../Assets/TankPrototype/Scripts/TankTestMode.cs))
- **목표**: 멀미를 유발하는 전체 화면 `Commander Camera` 전환을 제거하고, 잠망경 렌즈를 들여다보며 직접 회전·핑 지정.
- **작업**:
  - [ ] `Commander Camera` 출력을 `CommanderScopeView` RenderTexture로 연결하고, 잠망경 접안부 렌즈([CommanderScopeLens.shader](../Assets/TankPrototype/Shaders/CommanderScopeLens.shader))에 실시간 표시
  - [ ] 잠망경 양쪽 손잡이 Grab(회전) 또는 잡은 상태 썸스틱으로 외부 `Commander Camera` 좌우/상하 회전 구동
  - [ ] 렌즈 중앙 조준점 기준 레이캐스트 + 컨트롤러 **트리거 0.4초 홀드** → 렌즈 위 World Space 진행 링 표시 → 완료 시 기존 `CommanderMapView.TrySetTargetPing()` 호출 + 햅틱 피드백
  - [ ] `TankTestMode`의 전체화면 관측 전환(`IsUsingSight`의 카메라 교체 경로) 제거
- **완료 기준**: 내부 시점을 유지한 채 잠망경 렌즈로 외부 정찰 및 적 전차 핑 지정 가능 (멀미·화면 끊김 없음).

#### Phase 3-2 · 오른쪽 지도판 직접 포인터 핑 ([CommanderMapView.cs](../Assets/TankPrototype/Scripts/CommanderMapView.cs))
- **목표**: 전체 화면 `CommanderMapScreen` 팝업 없이, 전차장 오른쪽 물리 지도판(`CommanderMapBoard`)에서 바로 지면·적 핑 지정 및 해제.
- **작업**:
  - [ ] `CommanderMapBoard` World Space Canvas에 `TrackedDeviceGraphicRaycaster` 연결
  - [ ] 컨트롤러 UI 레이(또는 근접 포인터)로 지도판 위 좌표를 읽어 기존 `RequestGround()` / `RequestTarget()`(트리거) 및 `RequestClear()`(보조 버튼) 연결
  - [ ] 임무 브리핑/진행 체크 표시를 지도판 옆 또는 상단 World Space 패널에 상시 표시
- **완료 기준**: 전차장이 지도판에서 지면·적 핑 찍기 및 해제 시 조종수·포수 모니터(`MonitorPing`)와 적 아웃라인(`TankPingOutlineFeature`)에 즉시 반영.

#### Phase 3-3 · `Lobby.unity` & `Results.unity` World Space VR UI 전환
- **목표**: 게임 시작부터 종료·재입장까지 헤드셋을 벗거나 마우스를 잡지 않고 완주.
- **작업**:
  - [ ] 착수 전 **오픈 이슈 확정**: 로비 방 이름 입력 방식(4자리 자동 코드 / 프리셋 / VR 가상 키보드)
  - [ ] [Lobby.unity](../Assets/TankPrototype/Scenes/Lobby.unity): Stationary `XR Origin` + 양손 UI 레이 포인터 배치, 기존 Canvas를 World Space + `TrackedDeviceGraphicRaycaster`로 전환, [LobbyInput.cs](../Assets/TankPrototype/Scripts/LobbyInput.cs)의 방 생성/목록 입장 연결
  - [ ] [Results.unity](../Assets/TankPrototype/Scenes/Results.unity): Stationary `XR Origin` + UI 레이 포인터 배치, [ResultsScreen.cs](../Assets/TankPrototype/Scripts/ResultsScreen.cs) World Space 전환 및 로비 복귀 버튼 동작 확인
- **완료 기준**: 로비 방 생성/입장 → 카랑탕 진입 → 결과 화면 → 로비 복귀까지 컨트롤러 레이만으로 100% 조작 가능.

#### Phase 3-4 · 내부 레거시 HUD 정리 & 좌석 전환 UI
- **작업**:
  - [ ] PC용 `InteractionHUD`(중앙 레티클·Space 텍스트) 및 `ModeHUD` 비활성화/제거, `TankTestMode` 시작 모드 내부 고정(F8/F7 디버그 키는 에디터 전용으로 격리)
  - [ ] 싱글/테스트용 좌석 전환·Recenter·메뉴 접근용 경량 World Space 메뉴(컨트롤러 메뉴 버튼 토글) 구성
- **완료 기준**: HMD 내부에 불필요한 2D 오버레이나 PC 키 안내 잔재 없음.

#### Phase 3-5 · 전체 루프 VR 단독 완주 확인 & Phase 3 커밋
- **작업**:
  - [ ] 로비 → 카랑탕 3개 역할(주행·조준/장전/사격·잠망경/지도 핑) → 결과 화면까지 마우스·키보드 0회 사용 완주 테스트
  - [ ] `vr-port` 브랜치에 Phase 3 완료 커밋

---

### Phase 4 · 멀티플레이 동기화 · 성능 최적화 · 최종 빌드 검증
> **원칙**: 3인 협동 멀티플레이(Photon Fusion) 실전 환경에서 프레임·동기화·편의성을 최종 완성한다.

#### Phase 4-1 · 멀티플레이 아바타 시선·손 동기화 검증 및 보강
- **작업**:
  - [ ] Phase 1에서 연결한 HMD 기반 `CrewLook` 원격 머리 동기화(`RPC_SetLook` → `CrewHeadIK`) 3인 실전 검증
  - [ ] 필요 시 양손 로컬 포즈 동기화 추가(원격 `CrewHandIK`에 양손 타깃 연결)로 동승자 조작 모습 가시성 강화
  - [ ] 원격 포탄 운반(`CrewCarry.SamplePose`)·포미 상태·핑 동기화 회귀 확인
- **완료 기준**: 3인 접속 시 서로의 좌석·머리 회전·포탄 장전·핑이 어긋남 없이 동기화.

#### Phase 4-2 · 다중 RenderTexture 카메라 & VR 성능 최적화
- **작업**:
  - [ ] `DriverView`, `GunnerView`, `CarentanMinimap`, `CommanderScopeView` 카메라를 **현재 좌석/가시성 기준으로 활성화 제어**하거나 해상도·갱신 주기 튜닝
  - [ ] Unity Profiler로 CPU/GPU 프레임 타임(90Hz 기준 ≤ 11.1ms) 및 `GC.Alloc` 프로파일링
- **완료 기준**: 카랑탕 교전(적 AI + 포격 연기 + 다중 모니터 + 핑 아웃라인) 중 프레임 드롭 최소화.

#### Phase 4-3 · 햅틱·오디오·멀미 방지 폴리싱
- **작업**:
  - [ ] 발포 반동, 포미 개폐, 레버 중립 통과, 핑 확정, 피격 시 햅틱 진동 강도/지속시간 튜닝
  - [ ] 포탑 회전 멀미 테스트 결과에 따라 필요 시 회전 비네트 옵션 추가
  - [ ] 내부 3D 공간 오디오(포미, 포탄, 엔진, 피격) 거리감 확인
- **완료 기준**: 연속 15분 이상 실기 플레이 시 조작 피로·멀미 이슈 없음.

#### Phase 4-4 · Windows VR Player 빌드 & 3인 멀티 최종 검증
- **작업**:
  - [ ] `EditorBuildSettings` 및 Build Profile 씬 목록(`Lobby`, `Carentan`, `TempInterior`, `Results`) 최종 확인
  - [ ] 기본 Windows 빌드 출력(`source/Claustrophobia/BuildFile/Claustrophobia.exe`) 생성 및 실행 확인
  - [ ] 실제 별도 프로세스(Host + Client 2명, 실기 VR + `XR Device Simulator` 조합) 3인 멀티플레이 완주 및 콘솔/런타임 에러 0건 확인
  - [ ] `vr-port` 최종 커밋 및 문서 갱신

---

## 5. 확정 사항 및 후속 단계에서 결정할 항목

### 확정 완료
- **내부 기준 씬**: `TempInterior.unity` (`Carentan.unity`가 로드하는 내부 씬)
- **Phase 1 범위**: 기존 조작에는 개입하지 않고 **VR 헤드셋 카메라(HMD 시점)만 우선 이식**
- **포수 조이스틱 (Phase 2 예정)**: 썸스틱 보조 없이 **손으로 조이스틱을 기울이는 직접 조작만 사용**

### 후속 단계 진입 시 결정 (보류)
1. **주행 레버 해제 정책 (Phase 2)**: 조종수가 레버에서 손을 놓았을 때 현재 기어 유지 vs 중립 복귀.
2. **로비 방 이름 입력 (Phase 3)**: `Lobby.unity` 방 생성 시 자동 코드 / 프리셋 / VR 가상 키보드 중 선택.
