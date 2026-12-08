# 포탄 명중 연기 구현과 Inspector 조절

2026-12-08 기준 · Unity 6000.6.3f1 · Photon Fusion 2.1.3 Host Mode

Carentan에서 포탄이 벽, 바닥, 적 전차 등에 닿으면 호스트가 충돌점을 공유한다. 호스트와 접속 중인 게스트는 그 위치에서 각자의 로컬 연기 프리팹을 재생한다.

## 충돌에서 연기 재생까지

1. `TankProjectile.OnCollisionEnter()`는 초기화되지 않았거나 이미 처리가 끝난 포탄, 발사 전차 자신의 콜라이더와의 충돌을 걸러낸다. 실제 접촉점과 현재 Fusion 세션을 확보한 다음 `Finish()`로 기존 피격 처리와 포탄 제거를 진행한다. 메서드의 마지막에서 `ImpactSmokeSync.Broadcast(smokeRunner, point)`를 호출한다. [TankProjectile.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/TankProjectile.cs)
2. `ImpactSmokeSync`는 Carentan의 Tiger 네트워크 오브젝트에 붙어 있다. 호스트에서는 스폰될 때 세션의 연기 중계기로 등록되고, 세션이 끝나면 등록을 해제한다. 포탄이 제거된 후에도 이 중계기로 충돌 위치를 전송할 수 있다. [ImpactSmokeSync.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/ImpactSmokeSync.cs) · [Carentan.unity](../../../source/Claustrophobia/Assets/TankPrototype/Scenes/Carentan.unity)
3. `RPC_PlaySmoke(Vector3 point)`는 `RpcSources.StateAuthority → RpcTargets.All`의 기본 Reliable RPC다. 각 클라이언트가 전달받는 값은 **연기 시작 이벤트와 월드 좌표**다. 덩어리의 이동, 크기, 방출 타이밍은 각자의 Particle System이 계산한다. 이미 지나간 연기 이벤트는 늦게 접속한 플레이어에게 재생하지 않는다. [Photon Fusion RPC](https://doc.photonengine.com/fusion/v2/manual/data-transfer/rpcs)

## 로컬 풀과 프리팹 구성

- Carentan 씬의 **Impact Smoke Pool**이 시작할 때 프리팹을 **클라이언트마다 15개** 준비한다. 충돌 좌표로 비활성 인스턴스를 옮기고 활성화한 뒤 `Play(true)`로 루트와 자식 Particle System을 함께 재생한다. [ImpactSmokePool.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/ImpactSmokePool.cs)
- 두 Particle System의 방출과 마지막 파티클의 수명이 모두 끝나면 `IsAlive(true)`가 거짓이 된다. 그때 오브젝트를 비활성화해 재사용한다. 15개가 모두 사용 중이면 빈 `ExpandPool()`을 호출하고 이번 연기 재생을 건너뛴다. [ImpactSmokePool.cs](../../../source/Claustrophobia/Assets/TankPrototype/Scripts/ImpactSmokePool.cs)
- 프리팹의 루트 **BarrelContactSmoke**는 충돌과 동시에 13개를 사방으로 뿜는다. 자식 **Rising Smoke**는 0.5초부터 3초까지 0.5초 간격으로 한 개씩 총 6개를 방출한다. 두 시스템은 기존 로우폴리 연기에서 가져온 `shrub-round.fbx` 메시와 불투명 회색 재질을 사용한다. [BarrelContactSmoke.prefab](../../../source/Claustrophobia/Assets/TankPrototype/Prefabs/BarrelContactSmoke.prefab) · [원본 Smoke.prefab](<../../../source/Claustrophobia/Assets/polyperfect/Low Poly War Pack/Prefabs/FX/Smoke.prefab>)

## Inspector에서 조절하기

Unity의 **Project** 창에서 `BarrelContactSmoke.prefab`을 더블클릭해 Prefab Mode를 연다. **충돌 직후 연기**를 조절할 때는 루트를, **후속 연기**를 조절할 때는 자식 `Rising Smoke`를 선택한다.

| 조절할 것 | Inspector 위치 | 충돌 직후 | Rising Smoke |
| --- | --- | --- | --- |
| 처음 생성되는 범위 | **Particle System → Shape → Radius** | `0.04` | `0.12` |
| 덩어리의 시작 크기 | **Main → Start Size** | `0.16 ~ 0.30` | `0.21 ~ 0.38` |
| 생성 직후에 퍼지는 속도 | **Main → Start Speed** | `0.35 ~ 0.58` | `0` |
| 덩어리 하나의 수명 | **Main → Start Lifetime** | `1.15 ~ 1.65초` | `1.15 ~ 1.65초` |
| 방출 일정이 실행되는 시간 | **Main → Duration** | `0.15초` | `3.1초` |
| 처음 방출하는 시각 | **Emission → Bursts → Time** | `0초` | `0.5초` |
| 한 번에 나오는 수 | **Emission → Bursts → Count** | `13` | `1` |
| 방출 횟수 | **Emission → Bursts → Cycles** | `1` | `6` |
| 반복 방출 간격 | **Emission → Bursts → Interval** | 한 번 방출하므로 적용되지 않음 | `0.5초` |
| 위로 올라가는 속도 | **Velocity over Lifetime → Linear Y** | `0.67`, Space `World` | `0.67`, Space `World` |
| 시간에 따라 작아지는 정도 | **Size over Lifetime → Size** | 곡선 `1 → 0` | 곡선 `1 → 0` |

- `Radius`를 키우면 덩어리가 넓은 범위에서 태어난다. `Start Speed`를 키우면 태어난 뒤 더 빠르게 퍼진다. `Start Size`는 덩어리 하나의 시각적 크기를 바꾼다. [Shape 모듈](https://docs.unity.com/en-us/engine/6000.6/manual/visual-effects/particle-systems/particle-system-modules/part-sys-shape-module) · [Main 모듈](https://docs.unity.com/en-us/engine/6000.6/manual/visual-effects/particle-systems/particle-system-modules/part-sys-main-module)
- `Time`은 첫 방출까지의 대기 시간이다. `Cycles`에는 첫 방출이 포함된다. **마지막 방출 시각은 `Time + (Cycles - 1) × Interval`**이며, `Duration`은 이보다 길게 잡는다. 예를 들어 `Time = 0.5`, `Cycles = 6`, `Interval = 0.6`이면 마지막 방출은 3.5초이므로 `Duration = 3.6`으로 잡을 수 있다. [Emission 모듈](https://docs.unity.com/en-us/engine/6000.6/manual/visual-effects/particle-systems/particle-system-modules/part-sys-emission-module)
- `Looping`과 `Play On Awake`는 꺼져 있으며, `Rate over Time`과 `Rate over Distance`는 0이다. 두 시스템은 `Simulation Space = World`, `Renderer → Render Mode = Mesh`로 구성되어 있다. [BarrelContactSmoke.prefab](../../../source/Claustrophobia/Assets/TankPrototype/Prefabs/BarrelContactSmoke.prefab)

## 값 확인하기

Prefab Mode에서 조절할 Particle System을 선택한 뒤 **Scene 뷰 → Particle Effect**의 재생 버튼으로 확인한다. 프리팹에 저장한 값은 다음 Play Mode 진입이나 게임 실행 때 풀이 생성하는 15개 인스턴스에 적용된다. Windows 실행 파일에 반영할 때는 프리팹을 저장하고 다시 빌드한다. [Unity 파티클 미리 보기](https://docs.unity.com/en-us/engine/6000.6/manual/visual-effects/particle-systems/part-sys-usage)
