# 전차장 지도와 잠망경 핑

2026-12-04 기준 · `origin/main` `b4cd404`의 코드와 씬 배치

## 오른쪽 지도판에 실시간 지도 표시

**카랑탕 지도 카메라 → Render Texture → 전차장석 오른쪽 패널**

1. 오른쪽 패널에 `CommanderMapBoard` 프리팹을 배치했다. 내부 씬이 준비되면 `CommanderMapView.Bind()`가 기존 미니맵 카메라의 Render Texture를 오른쪽 패널과 확대 지도의 `RawImage`에 연결한다. [CommanderMapBoard.prefab](../Assets/TankPrototype/Prefabs/CommanderMapBoard.prefab)
2. `CarentanDrive.UpdateMinimap()`은 기본 전차장 시점에서 **오른쪽 지도판만 표시돼도** 미니맵 카메라를 켠다. 확대 지도나 잠망경을 쓰는 동안에는 오른쪽 지도판이 숨는다. [CarentanDrive.cs](../Assets/TankPrototype/Scripts/CarentanDrive.cs)
3. `CommanderMapView`는 Tiger의 위치와 방향, 임무 목표, 핑 좌표를 지도 카메라 기준으로 바꿔 패널 위 마커를 갱신한다. [CommanderMapView.cs](../Assets/TankPrototype/Scripts/CommanderMapView.cs)

## 확대 지도와 임무 브리핑

`CommanderMapView`는 지도 장치를 사용하면 `CommanderMapScreen`을 열고 임무 단계를 읽는다. 현재 단계에 맞춰 목표 마커를 **시가지 진입 구역 → 지휘관 전차 → 남쪽 복귀 구역**으로 옮긴다. 지휘관 격파로 복귀 단계에 들어갈 때 첫 체크를, 복귀 판정이 끝나면 두 번째 체크를 켠다. [CommanderMapScreen.prefab](../Assets/TankPrototype/Prefabs/CommanderMapScreen.prefab) · [카랑탕 남쪽 통로 임무](Carentan-South-Corridor-Mission.md)

## 지도와 잠망경에서 핑 지정 및 해제

| 입력 | 구현 |
| --- | --- |
| **지도에서 지면 좌클릭** | 지도 카메라에서 클릭한 위치로 레이를 쏴 지면에 맞은 월드 좌표를 저장한다. |
| **지도에서 적 좌클릭** | 지도에 투영된 적 전차 좌표와 클릭 위치를 비교해 범위 안에 있는 표적을 고른다. 격파 목표 아이콘을 클릭하면 지정 지휘관을 고른다. |
| **확대 지도 안에서 우클릭** | 어느 지점에서든 현재 지면 핑 또는 표적 핑을 해제한다. 아군과 임무 목표 표시는 유지된다. 지도 밖의 임무 설명창에서는 동작하지 않는다. |
| **잠망경에서 적을 좌클릭으로 0.4초 유지** | `CommanderSightTargeting`이 관측 카메라의 조준 위치에서 레이를 쏜다. 처음 맞은 적을 계속 조준하면 링이 차고, 조준이 끊기면 초기화된다. 링이 차면 지도 클릭과 같은 `TrySetTargetPing()`을 호출한다. [CommanderSightTargeting.cs](../Assets/TankPrototype/Scripts/CommanderSightTargeting.cs) |

표적 핑은 적이 이동하면 현재 위치를 따라간다. 표적이 파괴되거나 참조가 무효가 되면 핑이 사라진다. [CommanderMapView.cs](../Assets/TankPrototype/Scripts/CommanderMapView.cs)

## 승무원 화면과 적 윤곽

`MonitorPing`은 같은 핑을 좌석별 카메라에 투영한다. 화면 안에는 위치와 거리, 화면 밖에는 가장자리 방향 화살표와 거리를 붙인다. `TankPingOutlineFeature`는 핑이 붙은 적 한 대의 메시를 그려 벽에 가려진 부분에도 윤곽을 표시한다. [MonitorPing.cs](../Assets/TankPrototype/Scripts/MonitorPing.cs) · [TankPingOutlineFeature.cs](../Assets/TankPrototype/Scripts/TankPingOutlineFeature.cs)

초기 구현에서는 핑을 실행별로 저장했고 조종수·포수의 핑 표시가 `TankInterior`에 연결돼 있었다. 현재 카랑탕에서 쓰는 구성은 아래의 [Fusion 핑 동기화](#fusion-핑-동기화)를 참고한다.

## 빠른 확인

`3`으로 전차장석에 앉아 오른쪽 지도판을 확인한다. 지도 장치나 잠망경을 바라보고 `Space`를 눌러 사용한다. 확대 지도에서는 좌클릭으로 핑을 찍고, 잠망경에서는 우클릭 드래그로 시야를 돌린 뒤 적을 좌클릭으로 유지한다. `Space`나 `Esc`로 나온 뒤 오른쪽 지도판에서도 같은 핑을 확인한다.

## Fusion 핑 동기화

2026-12-11 추가 · 2026-12-14 수동 해제 추가 · Photon Fusion 2.1.3 Host Mode

### 입력에서 네트워크 상태까지

1. 확대 지도에서 지면을 클릭하면 `CommanderMapView`가 레이캐스트로 얻은 월드 좌표를 `TankPingSync.RequestGround()`에 넘긴다. 지도에서 적 전차를 선택하거나 잠망경으로 적을 지정하면 같은 `TrySetTargetPing()` 경로를 거쳐 `RequestTarget()`에 적 전차의 `NetworkId`를 넘긴다. [CommanderMapView.cs](../Assets/TankPrototype/Scripts/CommanderMapView.cs)
2. `TankPingSync`는 `RPC_RequestPing()`으로 요청을 Tiger의 State Authority인 호스트에 보낸다. 호스트는 `RpcInfo.Source`를 `TankCrewRegistry.CanCommand()`로 확인한다. 지면 요청은 호스트의 물리 씬과 지면 레이어로 다시 검사하고, 적 전차 요청은 `NetworkId`로 살아 있는 적 표적을 찾을 수 있을 때 승인한다. [TankPingSync.cs](../Assets/TankPrototype/Scripts/TankPingSync.cs) · [TankCrewRegistry.cs](../Assets/TankPrototype/Scripts/network/TankCrewRegistry.cs)
3. 호스트는 승인된 핑의 종류와 좌표 또는 `NetworkId`를 `[Networked] CurrentPing`에 기록한다. Fusion이 이 상태를 각 클라이언트에 복제한다. 전차 한 대에 활성 핑은 하나이며, 새 핑이 이전 핑을 교체한다. 적 전차 핑은 각 실행에서 해당 표적의 현재 위치를 읽는다. 표적을 더 이상 지정할 수 없거나 임무를 새로 준비하면 호스트가 핑 상태를 비운다. [Carentan.unity](../Assets/TankPrototype/Scenes/Carentan.unity) · [TankPingSync.cs](../Assets/TankPrototype/Scripts/TankPingSync.cs)
4. 전차장이 확대 지도 안을 우클릭하면 `ReadPing()`이 `RequestClear()`를 한 번 호출한다. 기존 RPC로 `Kind.None`을 받은 호스트는 동일한 전차장 권한 검사를 거쳐 `Clear()`로 공유 상태를 비운다. 각 화면은 이 상태를 읽어 핑과 관련된 거리·화살표·윤곽 표시를 해제한다.

### TempInterior 모니터 표시

`CarentanDrive`는 내부 씬이 준비되면 각 실행의 `CommanderMapView`에 Tiger의 `TankPingSync`를 연결한다. 확대 지도와 오른쪽 지도판도 이 공유 상태를 읽는다. [CarentanDrive.cs](../Assets/TankPrototype/Scripts/CarentanDrive.cs)

| 좌석 | TempInterior 연결 |
| --- | --- |
| 조종수 | `DriverScreen.ping` → `Display` 아래의 `Driver ping overlay` |
| 포수 | `GunnerSight.ping` → `screen` 아래의 `Gunner ping overlay` |

각 `MonitorPing`은 해당 좌석의 모니터 카메라를 받아 `CommanderMapView.TryGetCrewPing()`으로 읽은 위치를 화면에 투영한다. 내부 시점에서 해당 좌석의 화면이 활성화되면 마커와 거리를 표시하고, 핑이 시야 밖에 있으면 가장자리에 방향 화살표를 띄운다. [TempInterior.unity](../Assets/TankPrototype/Scenes/TempInterior.unity) · [MonitorPing.cs](../Assets/TankPrototype/Scripts/MonitorPing.cs)

### 멀티플레이 확인

1. 같은 방에 호스트와 게스트 두 명으로 접속한다. 호스트는 조종수, 첫 번째 게스트는 포수, 두 번째 게스트는 전차장을 맡는다.
2. 전차장이 확대 지도에서 지면에 핑을 찍고, 조종수와 포수는 내부 모니터에서 마커와 거리를 확인한다.
3. 전차장이 지도나 잠망경에서 적 전차에 핑을 찍는다. 두 모니터에서 적 전차 핑이 지면 핑을 교체하는지 확인한다. 적이 파괴되면 두 모니터에서 핑이 사라진다.
4. 지면 핑과 표적 핑을 각각 지정한 뒤 확대 지도 안을 우클릭한다. 두 모니터에서 핑과 관련 표시가 사라지고 지도에 임무 목표가 남는지 확인한다. 지도를 닫고 오른쪽 지도판과 잠망경에 이전 핑이 남지 않는지 살핀다.
5. 다시 핑을 찍고 임무 설명창을 우클릭하거나 잠망경에서 우클릭으로 시야를 돌려도 핑이 유지되는지 확인한다.

구현 검증에서는 Windows 검증 빌드 세 개를 한 PC에서 실행해 실제 Photon 방에 접속했다. 게스트 전차장의 지면 좌표와 적 전차 `NetworkId`가 두 수신 실행에서 일치했고, 두 모니터의 마커가 활성화됐다. 전차장 이외의 요청 거절과 표적 파괴 후 마커 제거도 확인했다.
