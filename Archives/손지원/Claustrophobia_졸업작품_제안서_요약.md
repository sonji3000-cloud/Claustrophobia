# Panzer Elite 졸업작품 제안서 요약

**세 사람이 한 대의 티거 전차에 탑승해, 각자 다른 시야와 장비로 카랑탕 임무를 완수하는 1인칭 온라인 협동 게임.**

- **게임 제목** — Panzer Elite
- **개발 프로젝트명** — Claustrophobia
- **Canva 프리셋** — [Beige Green and Black Modern Startup Pitch Deck Presentation](https://www.canva.com/templates/EAG5mFqvRn8-beige-green-and-black-modern-startup-pitch-deck-presentation/)
- **발표 구성** — 목차 없이 14장. 표지 1장, 개인별 준비 현황 1장, 필요성 3장, 접근방법 4장, 이득·경쟁 2장, 부록 3장.

## 개인별 준비 현황

| 구성원 | 관련 수강과목 | 관련 실습·개발 경험 |
| --- | --- | --- |
| 손지원 | [실제 수강과목명 기입] | Unity 전차 내부 상호작용과 장전 연출 제작, 전차 내부 및 카랑탕 맵 구성 |
| 김성찬 | [실제 수강과목명 기입] | 적 전차 AI 구현, 카랑탕 임무 및 전차장 지도·핑 구현 |
| 송광민 | 네트워크 게임 프로그래밍 [정식 과목명 확인] | TCP/IP 통신 실습, Photon Fusion 방 생성·참가 구현, 3대 PC 동시 접속·조작 시험 |

## 필요성 · Need

좁은 전차 안에서 좌석별로 볼 수 있는 정보와 조작할 수 있는 장비가 다르다. 이 제약이 표적 전달, 이동, 조준을 위한 팀 협력으로 이어지는지 연구한다. 최종 산출물은 세 명이 온라인으로 접속해 카랑탕 임무를 시작부터 종료까지 플레이하는 Windows 빌드다. VR에서는 착석 상태의 핵심 장치 조작을 목표로 한다.

- **조종수**는 전방 관측 화면과 공유된 핑을 보고 주행·정차·철수를 맡는다.
- **포수**는 조준경과 공유된 표적 방향을 보고 조준·장전·발사를 맡는다.
- **전차장**은 잠망경과 지도로 위험을 탐지하고, 표적 핑 공유·이동 방향 안내·장전 보조를 맡는다.

로비에서 좌석을 배정받고 카랑탕에 진입한다. 지정된 적 지휘관 전차를 격파한 뒤 남쪽 통로로 철수하면 성공하고, 아군 전차가 파괴되면 실패한다.

## 접근방법 · Approach

- **개발 환경과 시연 범위** — Unity 6.6, C#, URP, Photon Fusion 2, Blender, GitHub를 사용한다. 시연안은 플레이어 전차 1대, 카랑탕 맵 1개, PvE 임무 1개로 잡는다.
- **3인 공동 제어** — 호스트가 좌석과 조작 권한을 확인하고 이동·조준·장전·발사 결과를 공유한다. PC 프로토타입에서 내부 조작, 3인 접속·동시 조작, 임무 및 개별 적 AI의 구현 또는 시험 기록을 확보했다. 통합 시험에서는 좌석 중복, 발사 요청 중복 처리, 임무 결과 불일치 여부를 확인한다.
- **지휘관형 AI** — 현재 개별 적 전차는 순찰·교전·수색·복귀를 수행한다. 상위 AI가 관측 보고를 바탕으로 여러 전차에 수색·지원·복귀를 배정하는 구조를 연구한다. 같은 맵과 적 수에서 고정 순찰과 비교해 진입 경로별 대응 변화를 기록한다.
- **착석형 VR** — XR Interaction Toolkit을 검토하고 기존 레버·조준 장치·포탄 집기에 VR 입력을 연결한다. 확보한 헤드셋에서 주행 중 주변 시야 축소 옵션의 유무에 따라 불편감, 표적 식별, 조작 성공 여부를 비교한다.

## 이득 · Benefits

- **플레이 경험** — 표적 발견에서 팀원 대응까지 걸린 시간과 역할별 혼동 지점을 관찰해 시야와 역할 분담이 협동에 기여하는지 확인한다.
- **기술적 성과** — 하나의 전차를 공동으로 조작하는 권한 관리, 상황에 반응하는 적 AI, 착석형 VR 조작과 주행 편안함을 검증한다.
- **시장성 가설** — 소규모 친구 파티, 전차 시뮬레이션 팬, PC VR 이용자를 대상으로 한다. 공개 데모를 낼 경우 첫 임무 완주율, 역할별 만족도, 재플레이 의향을 확인한다.

## 경쟁 · Competition

| 비교 대상 | 기존 방식의 강점 | 우리 작품에서 검증할 차이 |
| --- | --- | --- |
| Steel Crew | 3인 공동 승무, VR 조작, 협동 임무 | 카랑탕 진입부터 철수까지 좌석별 시야와 표적 핑이 팀의 판단에 얼마나 관여하는가 |
| Tank Squad | 협동 전차전, 승무원 관리, 정비·보급 | 한 전차의 조작과 정보 공유에 집중한 첫 임무에서 세 사람이 역할을 얼마나 쉽게 익히는가 |
| 고정 순찰 AI | 적 경로와 교전 조건을 재현하기 쉬움 | 지휘관형 AI가 진입 경로에 따라 대응을 바꾸면서 플레이어에게 대응할 여유를 주는가 |

## 부록 · Appendix

### 역할 분담

- **손지원** — 게임 기획, 전차 내부 조작, 카랑탕 맵, VR 핵심 조작 연결.
- **김성찬** — 적 전차 AI, 임무 로직, 전차장 지도·핑, AI 비교 시나리오.
- **송광민** — Photon Fusion 로비·접속, 좌석·전차 상태 동기화, 세션 예외 처리.
- **공동** — 3인 통합 플레이테스트, 시연 영상 촬영, 발표 자료 제작.

### 개발 및 발표 준비 일정

| 시기 | 결과물 |
| --- | --- |
| 9–10월 | 게임 구조 설계 및 전차 조작·AI·네트워크 기초 프로토타입 |
| 11월–12월 초 | 내부 조작, 3인 접속, 카랑탕 임무 및 개별 적 AI 연결 |
| 12/9–12 (준비안) | 팀원별 수강과목 확인, 세 좌석과 카랑탕 임무 시연 촬영 |
| 12/13–16 (준비안) | 슬라이드 편집, 리허설, **12/16 PPT 완성** |
| 발표 이후 (개발안) | VR 핵심 조작 연결, 지휘관형 AI 비교, 3인 임무 통합 검증 |

### 참고문헌

- Photon Engine. [Fusion 2 Host Mode Tutorial](https://doc.photonengine.com/fusion/v2/tutorials/host-mode-basics/2-setting-up-a-scene).
- Unity Technologies. [XR Interaction Toolkit](https://docs.unity3d.com/Packages/com.unity.xr.interaction.toolkit@3.0/manual/index.html).
- Mike Booth. [The AI Systems of Left 4 Dead](https://cdn.akamai.steamstatic.com/apps/valve/2009/ai_systems_of_l4d_mike_booth.pdf#page=78). 2009.
- Ajoy S. Fernandes, Steven K. Feiner. [Combating VR Sickness through Subtle Dynamic Field-of-View Modification](https://www.cs.columbia.edu/2016/combating-vr-sickness/combating-vr-sickness.pdf). 2016.
- 비교 작품. [Steel Crew 공식 소개](https://store.steampowered.com/app/905970/Steel_Crew/), [협동 임무 추가 공지](https://steamcommunity.com/app/905970/allnews/), [Tank Squad 공식 소개](https://store.steampowered.com/app/1498130/Tank_Squad/).

**제출 전 확인** — 세 사람의 정식 수강과목명, 시연에 사용할 VR 기기와 조작 범위, 발표 이후 개발 일정을 확정한다. 초기 기획의 2~3인 범위 중 이 초안은 3인 시연을 기준으로 작성했다.
