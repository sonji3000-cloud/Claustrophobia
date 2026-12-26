# Director AI — 지휘관형 AI 개발 기록

## 0. 개발 목적 및 기본 구조

### 개발 목적

기존 적 전차 AI는 각자 플레이어를 탐지하고, 자신의 전투 상태에 따라 이동·조준·사격·이탈을 결정한다.

이 구조에 상위 AI인 `TankDirector`를 추가하여 여러 전차의 정보를 종합하고, 향후 전차 간 협력과 전술적 판단을 수행할 수 있도록 한다.

현재 개발 범위는 **지휘관이 전장 상황을 파악하기 위해 필요한 정보를 수집하는 단계**까지다.

### 기본 설계 원칙

- 지휘관형 AI는 개별 전차와 독립적으로 존재한다.
- 특정 전차에 지휘관 역할을 부여하지 않는다.
- 임무 시스템의 지휘관 전차와 구분한다.
- 개별 전차는 기존 AI에 따라 자율적으로 행동한다.
- 지휘관은 각 전차가 실제로 관측한 정보를 기반으로 상황을 파악한다.
- 모든 판단과 정보 수집은 호스트에서 수행한다.

### 전체 구성

```text
                    TankDirector
                     지휘관형 AI
                          │
         ┌──────────┬─────┴────┬──────────┐
         │          │          │          │
     EnemyReport EnemyReport EnemyReport EnemyReport
         A          B          C          D
         │          │          │          │
     Sherman A  Sherman B  Sherman C  Sherman D
         │          │          │          │
      개별 AI     개별 AI     개별 AI     개별 AI
```

각 전차는 자신의 센서와 전투 AI를 유지하며, 지휘관은 전차별 `EnemyReport`를 통해 필요한 정보를 관리한다.

---

## 1. 지휘관형 AI 기본 구조 구축

### 1.1 작업 목적

여러 적 전차의 정보를 종합하고 향후 명령을 내릴 수 있는 독립적인 상위 AI를 구성한다.

### 1.2 구현 내용

`TankDirector.cs`를 신규 작성하고 기존 Carentan 씬에 컴포넌트로 배치했다.

현재 Unity Hierarchy 구성은 다음과 같다.

```text
Carentan
└── Camera
    ├── CarentanDrive
    └── TankDirector
```

`Camera` 오브젝트는 기존 전차 배치 및 시험을 관리하는 `CarentanDrive`가 위치한 오브젝트다. 여기에 `TankDirector`를 함께 배치하여 기존 배치 정보를 전달받도록 구성했다.

지휘관 자체는 별도의 차체, 체력, 위치, 이동 경로를 가지지 않는다.

#### 지휘관이 관리하는 기본 정보

| 항목 | 변수 | 용도 |
|---|---|---|
| 실행 상태 | `IsActive` | 지휘관 작동 여부 |
| 판 식별자 | `RunId` | 각 시험 및 전투 구분 |
| 호스트 틱 | `Tick` | 시뮬레이션 시점 확인 |
| 경과 시간 | `Elapsed` | 전투 시작 이후 시간 |
| 플레이어 | `Player` | 관측 대상 식별 |
| 등록 전차 수 | `Count` | 현재 관리 중인 전차 수 |
| 전차 슬롯 수 | `SlotCount` | 배치된 전차의 슬롯 관리 |

### 1.3 작동 과정

```text
전투 및 배치 시험 시작
        ↓
CarentanDrive.BeginRound()
        ↓
판 ID 및 시작 시각 생성
        ↓
TankDirector.Bind()
        ↓
지휘관 활성화 및 전차 등록
        ↓
정보 수집
        ↓
전투 종료
        ↓
TankDirector.Unbind()
        ↓
등록 정보 및 이벤트 구독 해제
```

### 1.4 임무 시스템과의 관계

기존 임무에는 플레이어가 파괴해야 하는 고정 지휘관 전차가 존재한다.

이 전차와 지휘관형 AI는 각각 다른 역할을 담당한다.

| 구분 | 임무용 지휘관 전차 | 지휘관형 AI |
|---|---|---|
| 목적 | 임무 목표 | 적 전차 관리 및 전술 판단 |
| 물리적 개체 | 있음 | 없음 |
| 체력 | 있음 | 없음 |
| 파괴 가능 여부 | 가능 | 해당 없음 |
| 임무 의존성 | 있음 | 없음 |
| 특정 전차 생존 의존성 | 있음 | 없음 |

임무용 지휘관 전차가 파괴되더라도 `TankDirector`는 남아 있는 전차를 계속 관리한다.

### 1.5 검증 결과

- [x] 임무 없이 기존 전차 배치 시험에서 작동
- [x] 적 전차가 없는 상태에서도 활성화 가능
- [x] 등록된 전차가 모두 파괴되어도 지휘관 유지
- [x] 임무용 지휘관 전차 파괴 이후에도 정상 작동
- [x] 지휘관 비활성화 상태에서도 기존 임무 진행 가능
- [x] 전투 종료 시 기존 등록 정보 초기화

---

## 2. 개별 전차 등록 및 참조 관리

### 2.1 작업 목적

지휘관이 현재 전장에 존재하는 적 전차를 구분하고, 각 전차의 상태와 정보를 조회할 수 있도록 연결한다.

### 2.2 전차 등록 방식

기존 `CarentanDrive`는 전투 시작 전에 선택된 적 전차를 생성하고 `deployed` 배열에 보관한다.

지휘관은 해당 배열을 전달받아 유효한 전차를 등록한다.

```text
CarentanDrive
    │
    ├── deployed[0] → Sherman A
    ├── deployed[1] → Sherman B
    ├── deployed[2] → Sherman C
    └── deployed[3] → Sherman D
              │
              ↓
        TankDirector
              │
              ↓
     전차별 EnemyReport 생성
```

씬 전체를 반복적으로 탐색하지 않고, 기존 전차 생성 과정에서 확보한 참조를 활용한다.

### 2.3 EnemyReport 구성

전차 한 대당 하나의 `EnemyReport`를 생성한다.

`EnemyReport`는 지휘관이 특정 전차를 식별하고 해당 전차의 정보를 관리하기 위한 객체다.

| 참조 정보 | 대상 클래스 | 활용 목적 |
|---|---|---|
| 전차 슬롯 | `Slot` | 배치 위치 및 전차 구분 |
| 네트워크 ID | `NetworkId` | 실제 생성된 전차 식별 |
| 개별 AI | `TankAI` | 전차 AI 접근 |
| 관측 센서 | `TankSensor` | 플레이어 탐지 정보 |
| 전투 상태 | `TankCombat` | 전투 행동 및 상태 조회 |
| 주포 | `TankGun` | 사격 관련 정보 조회 |
| 체력 | `TankHealth` | 생존 및 피해 상태 조회 |
| 고정 여부 | `IsStationary` | 이동 가능 전차 구분 |

현재는 각 컴포넌트에 접근할 수 있는 참조를 확보한 상태이며, 이 중 관측 정보의 실제 수집까지 구현했다.

### 2.4 전차 파괴 및 제거 처리

전차가 파괴되거나 네트워크에서 제거되면 `TankAI.Removed` 이벤트를 통해 지휘관이 해당 사실을 전달받는다.

```text
Sherman B 파괴
        ↓
TankAI.Removed
        ↓
TankDirector.OnRemoved()
        ↓
B의 이벤트 구독 해제
        ↓
B의 EnemyReport 제거
```

전차가 제거되더라도 나머지 전차의 슬롯 번호는 유지한다.

| 슬롯 | 초기 상태 | B 파괴 이후 |
|---|---|---|
| 0 | Sherman A | Sherman A |
| 1 | Sherman B | 비어 있음 |
| 2 | Sherman C | Sherman C |
| 3 | Sherman D | Sherman D |

이를 통해 향후 특정 전차의 관측 기록, 명령 대상, 교전 이력을 연결할 때 전차 식별이 변경되는 문제를 방지한다.

### 2.5 검증 결과

| 시험 조건 | 결과 |
|---|---|
| D 단독 배치 | 정상 등록 |
| A~D 전체 배치 | 4대 정상 등록 |
| A·C 선택 배치 | 기존 슬롯 유지 |
| 적 전차 미배치 | 0대 정상 처리 |
| B 네트워크 제거 | B만 등록 해제 |
| 등록 전차 전멸 | 지휘관 활성 상태 유지 |
| 세션 종료 | 전체 참조 해제 |
| 중복 구독 검사 | 중복 없음 |

**1~2단계 검증은 총 7개 시나리오를 통과했다.**

[1~2단계 실제 테스트 로그](Tests/Director_AI/session01.log)

---

## 3. 개별 전차의 플레이어 관측 정보 수집

### 3.1 작업 목적

등록된 전차가 플레이어를 발견하거나 놓쳤을 때 지휘관이 해당 정보를 전달받고, 전차별로 마지막 관측 정보를 유지하도록 한다.

이를 통해 향후 지휘관이 다음과 같은 상황을 판단할 수 있는 기초 정보를 마련한다.

- 어느 전차가 플레이어를 발견했는가?
- 현재 몇 대가 플레이어를 관측하고 있는가?
- 플레이어를 마지막으로 목격한 위치는 어디인가?
- 마지막 목격 이후 얼마나 시간이 지났는가?
- 어떤 이유로 플레이어를 놓쳤는가?
- 이전에 놓쳤던 플레이어를 다시 발견했는가?

### 3.2 정보 수집 방식

기존 개별 전차의 `TankSensor`가 수행하는 탐지 결과를 활용한다.

```text
개별 전차 TankSensor
          │
          ├── 탐지 거리 검사
          ├── 시야각 검사
          ├── 장애물 가림 검사
          └── 발견 확정 검사
          │
          ↓
    Scanned 이벤트 발생
          │
          ↓
 EnemyReport.OnScanned()
          │
          ↓
 플레이어에 대한 센서 판정 조회
          │
          ↓
 EnemyReport.ApplySight()
          │
          ↓
 지휘관의 전차별 관측 정보 갱신
```

각 전차를 등록할 때 센서 이벤트를 구독하며, 센서 검사가 완료될 때마다 해당 결과를 전달받는다.

지휘관은 별도의 탐지 연산을 수행하지 않는다.

### 3.3 수집하는 정보

| 수집 항목 | 변수 | 설명 |
|---|---|---|
| 현재 관측 여부 | `IsVisible` | 현재 플레이어를 보고 있는가 |
| 발견 경험 | `HasSeen` | 플레이어를 한 번이라도 발견했는가 |
| 센서 판정 | `Sight` | 발견, 거리 초과, 가림 등 |
| 최근 검사 시각 | `LastScanAt` | 마지막 센서 검사 시각 |
| 현재 가림 물체 | `Blocker` | 시야를 차단한 물체 |
| 최초 발견 시각 | `FirstSeenAt` | 처음 플레이어를 발견한 시각 |
| 최근 발견 시각 | `AcquiredAt` | 최근 발견 또는 재발견 시각 |
| 마지막 목격 위치 | `LastSeenPosition` | 마지막으로 확인한 플레이어 위치 |
| 마지막 목격 시각 | `LastSeenAt` | 마지막으로 플레이어를 본 시각 |
| 시야 상실 시각 | `LostAt` | 플레이어를 놓친 시각 |
| 시야 상실 원인 | `LossReason` | 가림, 거리 초과 등 |
| 상실 당시 가림 물체 | `LossBlocker` | 상실 시점의 장애물 |
| 발견 횟수 | `Sightings` | 최초 발견 및 재발견 누적 |
| 상실 횟수 | `Losses` | 플레이어를 놓친 누적 횟수 |

### 3.4 관측 정보 갱신 규칙

| 상황 | 처리 방식 |
|---|---|
| 최초 발견 이전 | 목격 위치와 시각을 기록하지 않음 |
| 발견 확인 중 | 발견 확정까지 대기 |
| 최초 발견 | 최초 발견 시각 및 목격 위치 기록 |
| 지속 관측 | 마지막 목격 위치와 시각 갱신 |
| 시야 상실 | 상실 시각과 원인 기록 |
| 상실 상태 유지 | 마지막 목격 위치와 시각 유지 |
| 재발견 | 발견 횟수 증가 및 목격 정보 갱신 |
| 개별 센서 기억 만료 | 지휘관의 마지막 목격 기록 유지 |
| 전차 제거 | 해당 전차의 보고 및 구독 제거 |
| 전투 종료 | 전체 기록 초기화 |

#### 개별 전차의 기억과 지휘관의 기록

기존 개별 AI는 플레이어를 놓친 후 일정 시간이 지나면 기억이 만료된다.

지휘관은 이후에도 해당 전차가 마지막으로 확인했던 위치와 시각을 유지한다.

```text
플레이어 발견
      ↓
플레이어 시야 상실
      ↓
마지막 목격 위치 저장
      ↓
일정 시간 경과
      │
      ├── 개별 전차 → 기억 만료
      │
      └── 지휘관 → 마지막 관측 기록 유지
```

이 구조는 향후 오래된 관측 정보의 신뢰도, 수색 위치, 지원 필요성 등을 판단하는 데 활용할 수 있다.

---

### 3.5 Inspector 디버깅 기능

실행 중 `Camera → Tank Director`에서 수집 정보를 직접 확인할 수 있도록 구현했다.

#### 상태별 표시

| 표시 | 의미 |
|---|---|
| ⚪ 미발견 | 아직 플레이어를 발견한 적이 없음 |
| 발견 확인 중 | 탐지 확정 대기 |
| 🟢 관측 중 | 현재 플레이어를 관측 중 |
| 🟠 시야 상실 | 과거 발견했으나 현재 관측 불가 |
| 재발견 확인 중 | 다시 발견하기 위한 확인 진행 |
| 🟢 재발견 · 관측 중 | 플레이어 재발견 성공 |

등록된 전차마다 개별 관측 정보를 표시하고, 상단에는 전체 등록 수와 현재 관측 중인 전차 수를 표시한다.

---

### 3.6 실제 검증

#### 테스트 A. 건물에 의한 시야 상실 및 재발견

기존 적 전차 배치 시험에서 Sherman D 한 대를 배치하고, 플레이어를 서쪽 건물 뒤와 노출 지점 사이에서 이동시켰다.

D는 해당 위치에서 건물 가림을 재현하기 용이하여 선택했다.

![플레이어 시야 상실 테스트](Images/Director_AI/03_D_occluded.png)

| 경과 시간 | 발생 사건 | 지휘관 기록 |
|---|---|---|
| 0.016초 | 건물에 가려짐 | 미발견 |
| 0.891초 | 플레이어 노출 후 확인 | 발견 대기 |
| 1.219초 | 최초 발견 | 위치 기록 |
| 1.984초 | 건물에 의해 시야 상실 | 마지막 목격 위치 유지 |
| 2.531초 | 재발견 | 발견 횟수 증가 |
| 4.172초 | 두 번째 시야 상실 | 갱신된 목격 위치 유지 |
| 14.625초 | 개별 전차 기억 만료 확인 | 지휘관 기록 유지 |

플레이어가 건물 뒤로 이동했을 때 실제 X 좌표는 `-23`이었으나, 지휘관은 마지막으로 관측한 `-7`을 유지했다.

관측하지 못한 플레이어의 위치가 지휘관에게 실시간으로 전달되지 않는 것을 확인했다.

<details>
<summary>테스트 A의 추가 캡처 5장 펼치기</summary>

**01. 건물 뒤에서 시작한 Tiger를 아직 발견하지 못한 상태**

![Sherman D 미발견](Images/Director_AI/01_D_hidden.png)

**02. 틈으로 나온 Tiger를 처음 발견한 상태**

![Sherman D 최초 발견](Images/Director_AI/02_D_visible.png)

**04. 건물 뒤로 숨었다가 다시 나온 Tiger를 재발견한 상태**

![Sherman D 재발견](Images/Director_AI/04_D_reacquired.png)

**05. 시야 안에서 Tiger가 이동해 마지막 목격 위치가 갱신된 상태**

![Sherman D 관측 위치 갱신](Images/Director_AI/05_D_tracking.png)

**06. D의 센서 기억이 만료된 뒤에도 지휘관의 마지막 목격 기록이 남은 상태**

![Sherman D 기억 만료와 지휘관 기록 유지](Images/Director_AI/06_D_memory_expired.png)

</details>

#### 테스트 B. 전차별 독립적인 관측 정보 수집

Sherman A~D를 동시에 배치하고 플레이어를 각 전차의 전방으로 순차 이동시켰다.

![전차 4대 관측 정보 수집](Images/Director_AI/12_C_visible.png)

위 화면은 시험 시작 후 4.688초 시점이다.

| 전차 | 관측 상태 | 마지막 목격 시각 | 마지막 목격 위치 (X, Z) |
|---|---|---:|---|
| A | 시야 상실 | 1.750초 | (67.31, 24.00) |
| B | 시야 상실 | 3.281초 | (-164.99, 29.48) |
| C | 관측 중 | 4.594초 | (20.01, 64.16) |
| D | 미발견 | 없음 | 없음 |

각 전차의 관측 정보가 독립적으로 유지되는 것을 확인했다.

<details>
<summary>테스트 B의 추가 캡처 8장 펼치기</summary>

**07. A~D 네 대를 배치한 직후**

![네 전차 모두 미발견](Images/Director_AI/07_ABCD_initial.png)

**08. A가 Tiger를 발견한 상태**

![Sherman A 관측 중](Images/Director_AI/08_A_visible.png)

**09. A가 Tiger를 놓친 상태**

![Sherman A 시야 상실](Images/Director_AI/09_A_lost.png)

**10. B가 Tiger를 발견한 상태**

![Sherman B 관측 중](Images/Director_AI/10_B_visible.png)

**11. B가 Tiger를 놓친 상태**

![Sherman B 시야 상실](Images/Director_AI/11_B_lost.png)

**13. C가 Tiger를 놓친 상태**

![Sherman C 시야 상실](Images/Director_AI/13_C_lost.png)

**14. D가 Tiger를 발견한 상태**

![Sherman D 관측 중](Images/Director_AI/14_D_visible.png)

**15. 네 전차가 모두 한 번씩 Tiger를 발견하고 놓친 상태**

![네 전차 모두 시야 상실](Images/Director_AI/15_D_lost.png)

</details>

#### 테스트 C. 센서 원본과 지휘관 수집 정보 대조

검증용 코드를 통해 센서의 실제 검사 결과와 `EnemyReport`에 저장된 데이터를 비교했다.

| 검증 항목 | 결과 |
|---|---:|
| D 단독 배치 센서 검사 | 136/136 |
| A~D 동시 배치 센서 검사 | 256/256 |
| 발견·상실·재발견 이벤트 | 12/12 |
| 캡처 시점의 전차별 기록 | 42/42 |
| 센서와 지휘관 기록 불일치 | 0건 |

총 392회의 센서 검사 결과가 지휘관 기록과 일치했다.

이번 시험은 Unity 로컬 호스트 환경에서 플레이어 위치를 자동으로 변경하여 진행했다. 실제 멀티플레이 환경 검증과 센서 자체의 탐지 정확도 평가는 별도 진행이 필요하다.

#### 검증 자료

- [전체 테스트 캡처 15장](Images/Director_AI/) · [검증 로그 모음](Tests/Director_AI/)
- [관측 시험 실행 로그](Tests/Director_AI/run02.log) · [관측 이벤트 비교 기록](Tests/Director_AI/events.tsv)
- [D 단독 관측 검사 기록](Tests/Director_AI/R1_scans.tsv) · [캡처 시점별 기록](Tests/Director_AI/R1_captures.tsv) · [배치 시험 로그](Tests/Director_AI/R1_trial.tsv)
- [A~D 전체 관측 검사 기록](Tests/Director_AI/R2_scans.tsv) · [캡처 시점별 기록](Tests/Director_AI/R2_captures.tsv) · [배치 시험 로그](Tests/Director_AI/R2_trial.tsv)

---

## 4. 구현 관련 파일

| 파일 | 담당 기능 |
|---|---|
| [`TankDirector.cs`](../Assets/TankPrototype/Scripts/TankDirector.cs) | 지휘관 실행 및 전차 등록 관리 |
| [`EnemyReport.cs`](../Assets/TankPrototype/Scripts/EnemyReport.cs) | 전차별 참조 및 관측 정보 저장 |
| [`TankAI.cs`](../Assets/TankPrototype/Scripts/TankAI.cs) | 전차 제거 이벤트 전달 |
| [`TankSensor.cs`](../Assets/TankPrototype/Scripts/TankSensor.cs) | 탐지 결과 제공 |
| [`CarentanDrive.cs`](../Assets/TankPrototype/Scripts/CarentanDrive.cs) | 배치 시작·종료 및 지휘관 연결 |
| [`CarentanTrialLog.cs`](../Assets/TankPrototype/Scripts/CarentanTrialLog.cs) | 기존 배치 시험 이벤트 기록 |
| [`TankDirectorEditor.cs`](../Assets/TankPrototype/Editor/TankDirectorEditor.cs) | 지휘관 관측 정보 Inspector 표시 |
| [`TankSensorEditor.cs`](../Assets/TankPrototype/Editor/TankSensorEditor.cs) | 센서 판정 표시 |
| [`CarentanDriveEditor.cs`](../Assets/TankPrototype/Editor/CarentanDriveEditor.cs) | 시험 설정 및 플레이어 이동 제어 |
| [`Carentan.unity`](../Assets/TankPrototype/Scenes/Carentan.unity) | 지휘관 컴포넌트 배치와 참조 연결 |

---

## 5. 현재 개발 진행 상황

| 작업 | 진행 상태 |
|---|---|
| 지휘관형 AI 기본 구조 구축 | ✅ 완료 |
| 개별 전차 등록 및 참조 관리 | ✅ 완료 |
| 전차별 플레이어 관측 정보 수집 | ✅ 완료 |
| 관측 정보 Inspector 시각화 | ✅ 완료 |
| 기존 전차 배치 시험 연동 | ✅ 완료 |
| 전차별 전투 상태 수집 | 미구현 |
| 사격 가능 여부 및 실제 발사 정보 수집 | 미구현 |
| 개별 전차 교전 여부 판단 | 미구현 |
| 전체 전장 상황 종합 판단 | 미구현 |
| 지원 필요성 판단 | 미구현 |
| 명령 생성 및 전달 | 미구현 |
| 명령 수행 결과 평가 | 미구현 |

현재 지휘관은 **어떤 전차가 플레이어를 언제, 어디에서 발견하고 놓쳤는지 파악할 수 있는 상태**다.

다만 해당 전차가 실제로 교전 중인지, 지원이 필요한지, 다른 전차를 어디로 이동시켜야 하는지에 대한 판단은 아직 수행하지 않는다.
