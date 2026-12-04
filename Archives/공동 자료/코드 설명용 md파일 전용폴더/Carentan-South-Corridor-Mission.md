# 카랑탕 남쪽 통로 임무

2026-12-04 기준 · `origin/main` `b4cd404`의 코드와 씬 배치

**남쪽 도로 출발 → 시가지 진입 → 지휘관 Sherman 격파 → 남쪽 통로로 복귀**

## 씬에서 임무 시작

`Carentan` 씬에 Tiger 출발점, 지휘관 배치점, 진입·복귀 구역을 두고 `CarentanDrive`에 연결했다. 두 구역은 `BoxCollider`로 범위를 지정한다. 전차와 내부 씬이 준비되면 호스트가 지휘관과 순찰 적을 생성하고, Tiger를 출발점에 놓은 뒤 `CarentanMission.Begin()`을 호출한다. [Carentan.unity](../Assets/TankPrototype/Scenes/Carentan.unity) · [CarentanDrive.cs](../Assets/TankPrototype/Scripts/CarentanDrive.cs)

## 임무 단계 판정

Tiger에 붙은 `CarentanMission`이 호스트에서 차체의 이전·현재 위치와 지정 지휘관의 파괴 상태를 확인한다.

| 판정 | 구현 |
| --- | --- |
| **시가지 진입** | 두 틱 사이의 차체 이동 경로가 진입 구역과 만났는지 확인한다. 빠르게 통과해도 진입을 잡는다. |
| **지휘관 격파** | 지정 프리팹의 `TankHealth.Destroyed`가 참이 되면 복귀 단계로 넘어간다. 시가지 진입 전에 격파해도 복귀 단계가 시작된다. |
| **남쪽 복귀** | 복귀 구역의 시가지 쪽 면(`+Z`)으로 들어가 남쪽 면(`-Z`)으로 나가면 성공 처리한다. 옆으로 나가거나 되돌아가면 통과 기록을 초기화한다. |
| **임무 실패** | 임무 진행 중 Tiger가 파괴되면 실패 처리한다. |

호스트가 판정한 단계는 Fusion의 `NetworkPhase`에 저장된다. 전차장 지도는 이 값을 읽어 다음 목표와 완료 체크를 갱신한다. [CarentanMission.cs](../Assets/TankPrototype/Scripts/CarentanMission.cs) · [전차장 지도와 잠망경 핑](Tank-Commander-Map-and-Ping.md)

## 고정 지휘관 Sherman

지정 표적 프리팹에서 `TankAI.stationary`를 켜고 차체 Rigidbody를 키네마틱으로 유지한다. `UpdateGuard()`가 센서에 잡힌 표적을 기존 조준·사격 코드로 넘긴다. 차체는 고정된 채 포탑과 포신이 움직이고, 표적을 놓치면 사격을 중단한다. 피격과 파괴는 공용 `TankHealth`가 처리한다. [CommanderTank-Sherman.prefab](../Assets/TankPrototype/Prefabs/CommanderTank-Sherman.prefab) · [TankAI.cs](../Assets/TankPrototype/Scripts/TankAI.cs)

일반 Sherman A~D는 기존 `TankCombat.StartPatrol()`을 사용해 NavMesh 경로를 따라 순찰한다. [TankAI.md](TankAI.md)

## 빠른 확인

`Carentan` 씬의 `Layout`을 **임무 · 남쪽 통로 (기존)**로 두고 Play한다. Inspector의 **현재 임무**, **마지막 전환 사유**, **지휘관 전차 HP**로 단계 전환을 확인한다. **Tiger를 사격 위치로**는 진입을 건너뛰어 피탄·파괴를 확인하는 버튼이다. [CarentanDriveEditor.cs](../Assets/TankPrototype/Editor/CarentanDriveEditor.cs)
