# 전차장 지도와 잠망경 핑

2026-12-04 기준 · `origin/main` `b4cd404`의 코드와 씬 배치

## 오른쪽 지도판에 실시간 지도 표시

**카랑탕 지도 카메라 → Render Texture → 전차장석 오른쪽 패널**

1. 오른쪽 패널에 `CommanderMapBoard` 프리팹을 배치했다. 내부 씬이 준비되면 `CommanderMapView.Bind()`가 기존 미니맵 카메라의 Render Texture를 오른쪽 패널과 확대 지도의 `RawImage`에 연결한다. [CommanderMapBoard.prefab](../Assets/TankPrototype/Prefabs/CommanderMapBoard.prefab)
2. `CarentanDrive.UpdateMinimap()`은 기본 전차장 시점에서 **오른쪽 지도판만 표시돼도** 미니맵 카메라를 켠다. 확대 지도나 잠망경을 쓰는 동안에는 오른쪽 지도판이 숨는다. [CarentanDrive.cs](../Assets/TankPrototype/Scripts/CarentanDrive.cs)
3. `CommanderMapView`는 Tiger의 위치와 방향, 임무 목표, 핑 좌표를 지도 카메라 기준으로 바꿔 패널 위 마커를 갱신한다. [CommanderMapView.cs](../Assets/TankPrototype/Scripts/CommanderMapView.cs)

## 확대 지도와 임무 브리핑

`CommanderMapView`는 지도 장치를 사용하면 `CommanderMapScreen`을 열고 임무 단계를 읽는다. 현재 단계에 맞춰 목표 마커를 **시가지 진입 구역 → 지휘관 전차 → 남쪽 복귀 구역**으로 옮긴다. 지휘관 격파로 복귀 단계에 들어갈 때 첫 체크를, 복귀 판정이 끝나면 두 번째 체크를 켠다. [CommanderMapScreen.prefab](../Assets/TankPrototype/Prefabs/CommanderMapScreen.prefab) · [카랑탕 남쪽 통로 임무](Carentan-South-Corridor-Mission.md)

## 지도와 잠망경에서 핑 찍기

| 입력 | 구현 |
| --- | --- |
| **지도에서 지면 클릭** | 지도 카메라에서 클릭한 위치로 레이를 쏴 지면에 맞은 월드 좌표를 저장한다. |
| **지도에서 적 클릭** | 지도에 투영된 적 전차 좌표와 클릭 위치를 비교해 범위 안에 있는 표적을 고른다. 격파 목표 아이콘을 클릭하면 지정 지휘관을 고른다. |
| **잠망경에서 적을 좌클릭으로 0.4초 유지** | `CommanderSightTargeting`이 관측 카메라의 조준 위치에서 레이를 쏜다. 처음 맞은 적을 계속 조준하면 링이 차고, 조준이 끊기면 초기화된다. 링이 차면 지도 클릭과 같은 `TrySetTargetPing()`을 호출한다. [CommanderSightTargeting.cs](../Assets/TankPrototype/Scripts/CommanderSightTargeting.cs) |

표적 핑은 `TankTarget`을 저장하고 적이 이동할 때마다 현재 위치를 읽는다. 파괴되거나 참조가 무효가 되면 핑을 비운다. [CommanderMapView.cs](../Assets/TankPrototype/Scripts/CommanderMapView.cs)

## 승무원 화면과 적 윤곽

`MonitorPing`은 같은 핑을 좌석별 카메라에 투영한다. 화면 안에는 위치와 거리, 화면 밖에는 가장자리 방향 화살표와 거리를 붙인다. `TankPingOutlineFeature`는 핑이 붙은 적 한 대의 메시를 그려 벽에 가려진 부분에도 윤곽을 표시한다. [MonitorPing.cs](../Assets/TankPrototype/Scripts/MonitorPing.cs) · [TankPingOutlineFeature.cs](../Assets/TankPrototype/Scripts/TankPingOutlineFeature.cs)

핑은 각 실행의 `CommanderMapView`에 로컬로 저장된다. 조종수·포수 화면의 핑 참조는 `TankInterior`에 연결돼 있다. 현재 카랑탕 기본 내부 씬인 `TempInterior`에는 전차장 기능이 연결돼 있고 조종수·포수의 핑 참조는 비어 있다. [TankInterior.unity](../Assets/TankPrototype/Scenes/TankInterior.unity) · [TempInterior.unity](../Assets/TankPrototype/Scenes/TempInterior.unity)

## 빠른 확인

`3`으로 전차장석에 앉아 오른쪽 지도판을 확인한다. 지도 장치나 잠망경을 바라보고 `Space`를 눌러 사용한다. 확대 지도에서는 좌클릭으로 핑을 찍고, 잠망경에서는 우클릭 드래그로 시야를 돌린 뒤 적을 좌클릭으로 유지한다. `Space`나 `Esc`로 나온 뒤 오른쪽 지도판에서도 같은 핑을 확인한다.
