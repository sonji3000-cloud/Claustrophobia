# Carentan 임무 진행 동기화

2026-12-07 구현 · Unity 6000.6.3f1 · Photon Fusion 2.1.3 Host Mode

호스트가 시가지 진입, 지휘관 Sherman 격파, 남쪽 통로 복귀를 판정한다. Tiger에 붙은 공통 실행기 `MissionRunner`가 각 목표의 완료 여부와 현재 단계를 Fusion으로 복제한다. 각 클라이언트는 받은 상태로 전차장 임무판을 갱신하고, 목표 완료와 임무 결과를 자기 화면에 표시한다. [남쪽 통로 임무의 기존 설계](Carentan-South-Corridor-Mission.md)

## 스크립트별 역할

| 파일 | 구현 내용 |
| --- | --- |
| [MissionRunner.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/MissionRunner.cs) | 공통 네트워크 실행기. 현재 단계의 조건을 검사하고 `NetworkProgress`를 기록한다. 상태가 바뀌면 `ProgressChanged`를 발행한다. |
| [MissionRule.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/MissionRule.cs) | 맵별 규칙의 추상 클래스. 초기 상태, 단계별 조건 목록, 틱당 입력값 수집, 개별 조건 판정의 인터페이스를 정의한다. |
| [MissionProgress.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/MissionProgress.cs) | Fusion `INetworkStruct`. 임무 상태, 현재 단계, 실제 완료한 항목을 하나의 값으로 담는다. |
| [CarentanMissionRule.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/CarentanMissionRule.cs) | Tiger의 이동 경로, 진입·복귀 구역, 두 전차의 파괴 상태를 사용해 단계 전환을 계산한다. |
| [CarentanMission.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/CarentanMission.cs) | Carentan 씬의 참조로 규칙을 생성한다. 공통 진행 상태를 Carentan 단계와 공지 문구로 해석한다. |
| [CarentanDrive.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/CarentanDrive.cs) | 내부 씬이 준비되면 임무판과 공지 HUD를 연결한다. 호스트에서 표적과 Tiger 배치를 마치고 임무를 시작한다. |
| [CommanderMapView.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/CommanderMapView.cs) | 상태 변경을 구독해 임무판의 완료 체크, 진행 중인 항목 강조, 성공·실패 제목을 갱신한다. |
| [MissionAnnouncement.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/MissionAnnouncement.cs) | 이전 상태와 새 상태를 비교해 공지 문구를 얻고, 대기열에 넣어 화면 상단에 차례로 표시한다. 기본 표시 시간은 3초다. |
| [TankInterior.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/TankInterior.cs) | 내부 씬에 배치한 임무판과 공지 컴포넌트의 참조를 제공한다. |

## 초기화부터 화면 표시까지

```mermaid
flowchart TD
    A["TankSceneLink · Ready"] --> B["CarentanDrive · 임무판과 HUD 연결"]
    B --> C["호스트 · 표적과 Tiger 배치"]
    C --> D["CarentanMission.Begin · 맵 규칙 생성"]
    D --> E["MissionRunner.Begin · 시가지 진입 단계 시작"]
    E --> F["AfterTick · 현재 단계의 조건 판정"]
    F --> G["NetworkProgress 갱신"]
    G --> H["Fusion 상태 복제"]
    H --> I["각 클라이언트의 ProgressChanged"]
    I --> J["전차장 임무판 갱신"]
    I --> K["승무원 공지 표시"]
```

1. `MissionRunner.Spawned()`가 상태를 읽을 수 있게 설정하고 초기 상태를 통지한다. `CarentanDrive.OnStageChanged(Ready)`는 호스트와 게스트에서 임무판과 공지 HUD를 연결한다.
2. 호스트의 `PrepareMission()`이 지정 Sherman과 순찰 전차를 배치하고 Tiger를 출발점에 놓는다. 이어서 `CarentanMission.Begin()`이 진입·복귀 구역, Tiger의 `Rigidbody`와 체력, 지정 표적의 체력을 `CarentanMissionRule`에 넘긴다.
3. 호스트의 `MissionRunner`는 `IAfterTick.AfterTick()`에서 State Authority와 정방향 틱을 확인한다. 규칙의 `Sample()`로 Tiger의 이전·현재 위치를 확보하고, `Check()`를 현재 단계의 조건 순서대로 실행한다. 상태를 바꾸는 첫 조건에서 이번 틱의 검사를 끝낸다.
4. `Apply()`가 다음 단계의 조건 목록을 선택하고 `[Networked] NetworkProgress`에 진행 상태를 기록한다. 성공하거나 실패하면 조건 목록을 비우므로 이후 틱에는 임무를 판정하지 않는다.
5. Fusion이 복제한 상태의 변경을 `OnChangedRender`가 감지하면 `ProgressChanged`를 발행한다. 임무판은 현재 값을 읽어 다시 열었을 때도 상태를 표시한다. HUD는 연결 시점의 진행 상태를 기준으로 삼고, 그 이후에 새로 완료된 목표와 종료 결과를 공지한다.

## 복제 상태와 조건 우선순위

| 필드 | 의미 |
| --- | --- |
| `Status` | `Preparing`, `Active`, `Succeeded`, `Failed` 중 하나다. |
| `Step` | 진행 중인 맵의 단계 번호다. Carentan에서는 시가지 진입, 표적 격파, 남쪽 복귀를 구분한다. 종료 화면은 `Status`를 우선해 표시한다. |
| `Completed` | 완료한 항목의 비트 집합이다. Carentan은 진입 `1`, 표적 격파 `2`, 복귀 `4`를 사용한다. |

| 현재 단계 | 검사 순서와 결과 |
| --- | --- |
| 시가지 진입 | Tiger 파괴 → 실패. 지정 Sherman 파괴 → 복귀. 두 틱 사이의 이동 경로가 진입 구역을 통과 → 표적 격파 단계. |
| 표적 격파 | Tiger 파괴 → 실패. 지정 Sherman 파괴 → 복귀 단계. |
| 남쪽 복귀 | Tiger 파괴 → 실패. 복귀 구역의 시가지 쪽 `+Z` 면으로 들어가 남쪽 `-Z` 면으로 통과 → 성공. |

진입 전에 Sherman을 격파하면 복귀 단계로 이동하고, 임무판에는 격파만 완료로 표시된다. Tiger가 파괴되어 실패하더라도 그전에 완료한 항목은 유지된다. 진입·복귀 구역 검사에 쓰는 이전 위치와 통과 기록은 호스트의 규칙 객체가 관리한다. 클라이언트의 UI는 복제된 상태를 읽는다.

## 씬과 프리팹 연결

| 에셋 | 연결 |
| --- | --- |
| [Carentan.unity](../../../source/Claustrophobia/Assets/TankPrototype/Scenes/Carentan.unity) | Tiger의 `CarentanMission.runner`에 `MissionRunner`를 연결한다. Tiger의 `NetworkObject.NetworkedBehaviours`에도 실행기가 등록되어 있다. |
| [CommanderMapScreen.prefab](../../../source/Claustrophobia/Assets/TankPrototype/Prefabs/CommanderMapScreen.prefab) | 기존 격파·복귀 행에 시가지 진입 행과 완료 체크를 추가했다. |
| [TempInterior.unity](../../../source/Claustrophobia/Assets/TankPrototype/Scenes/TempInterior.unity) · [TankInterior.unity](../../../source/Claustrophobia/Assets/TankPrototype/Scenes/TankInterior.unity) | 두 씬 모두에 공지용 `Mission HUD`와 임무판 참조를 저장했다. 현재 Carentan의 `TankSceneLink`는 `TempInterior`를 로드한다. |

다른 맵에서 실행기를 재사용할 때는 그 맵의 `MissionRule` 구현에서 `Begin()`, `GetConditions()`, `Sample()`, `Check()`를 정의한다. 맵의 초기화 코드가 씬 참조를 모아 규칙을 만들고 `MissionRunner.Begin()`에 넘긴다. 단계 이름, 완료 비트의 의미, 공지 문구는 맵에서 정의한다.

## 빌드와 수동 확인

- Windows 64비트 플레이어 빌드 결과는 `Success`다. [실행 파일](../../../source/Claustrophobia/Builds/MissionRunner/Player/Claustrophobia.exe) · [빌드 로그](../../../source/Claustrophobia/Builds/MissionRunner/WindowsBuild.log)
- 요청에 따라 빌드 후 플레이어 실행, Play Mode, 호스트·게스트 접속 테스트는 수행하지 않았다.

| 수동 확인 항목 | 기대 동작 |
| --- | --- |
| 호스트와 게스트를 같은 방에 접속시켜 진입·격파·복귀 순서로 진행 | 각 목표의 체크가 전차장 임무판에 표시되고 모든 승무원 화면에 완료 공지가 뜬다. |
| 진입 전에 지정 Sherman 격파 | 복귀가 현재 목표가 되고 시가지 진입에는 완료 체크가 생기지 않는다. |
| 중간 목표 완료 후 Tiger 파괴 | 실패 공지가 뜨고 전차장 임무판에 이전 완료 항목이 남는다. |
| 진행 중인 방에 게스트 추가 접속 | 전차장 임무판은 접속 시점의 단계와 완료 항목을 표시하고, HUD는 접속 이후의 변경부터 공지한다. |
