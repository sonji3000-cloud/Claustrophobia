using System;
using System.Collections.Generic;
using Fusion;
using UnityEngine;
using UnityEngine.InputSystem;

public sealed class CarentanDrive : MonoBehaviour
{
	private enum Layout
	{
		[InspectorName("기존 도로 주행")] Road,
		[InspectorName("광장 순찰만")] MarketPatrol,
		[InspectorName("광장 20m 교전")] MarketNear,
		[InspectorName("광장 35m 교전")] MarketFar,
		[InspectorName("시장 남쪽 진입")] SouthEntry,
		[InspectorName("광장 사선 차단 · 위치 변경")] ShotBlock,
		[InspectorName("광장 근거리 · 후방 열림")] RearOpen,
		[InspectorName("광장 근거리 · 후방 막힘")] RearBlocked,
		[InspectorName("진입 비교 · 남쪽 1대")] EntrySouth,
		[InspectorName("진입 검증 · 서쪽 1대")] EntryWest,
		[InspectorName("진입 비교 · 2대 순차")] EntryStaggered,
		[InspectorName("진입 비교 · 2대 동시")] EntryTogether,
		[InspectorName("맵 변경 · 중앙 연결로 주행")] CentralDrive,
		[InspectorName("맵 변경 · 시장 서쪽 틈 교전")] WestGap,
		[InspectorName("적 배치 디버그")] Deployment,
		[InspectorName("임무 · 남쪽 통로 (기존)")] Mission
	}

	private enum Trial
	{
		[InspectorName("적 전차 배치 (A–D)")] Combat,
		[InspectorName("임무 · 고정 지휘관 Sherman")] Mission
	}

	[Flags]
	private enum DeploymentEnemies
	{
		None = 0,
		A = 1 << 0,
		B = 1 << 1,
		C = 1 << 2,
		D = 1 << 3,
		All = A | B | C | D
	}

	private enum DeploymentStart
	{
		[InspectorName("남쪽 도로")] SouthRoad,
		[InspectorName("남쪽 코너")] SouthCorner,
		[InspectorName("서쪽 틈 건물 뒤")] WestGap
	}

	private enum DeploymentState { Preparing, Ready, Running, Stopped }

	[Serializable]
	private sealed class DeploymentSlot
	{
		public Transform Spawn;
		public Transform[] Waypoints;
	}

	[SerializeField] private TankSceneLink sceneLink;
	[SerializeField] private TankDirector director;
	[SerializeField] private NetworkObject enemyPrefab;
	[SerializeField] private Transform enemySpawn;
	[SerializeField] private Transform[] patrol;
	[SerializeField] private Transform offRoad;
	[SerializeField] private Camera followCamera;
	[SerializeField] private LayerMask groundMask = 1;

	[Header("시장 광장 시험")]
	[SerializeField, Tooltip("Play를 누르기 전에 배치를 선택합니다.")] private Layout layout;
	[SerializeField] private Transform marketSpawn;
	[SerializeField] private Transform[] marketPatrol;
	[SerializeField] private Transform nearTarget;
	[SerializeField] private Transform farTarget;

	[Header("시장 남쪽 진입 시험")]
	[SerializeField] private Transform southSpawn;
	[SerializeField] private Transform[] southPatrol;
	[SerializeField] private Transform southPlayerStart;
	[SerializeField] private Transform southContact;
	[SerializeField] private Transform southCover;

	[Header("광장 교전 기동 시험")]
	[SerializeField] private Transform maneuverSpawn;
	[SerializeField] private Transform[] maneuverPatrol;
	[SerializeField] private Transform blockedShotTarget;
	[SerializeField] private Transform closeTarget;
	[SerializeField] private GameObject shotObstacle;
	[SerializeField] private GameObject rearObstacle;

	[Header("광장 진입로 비교")]
	[SerializeField] private Transform entryTiger;
	[SerializeField] private Transform southEntrySpawn;
	[SerializeField] private Transform[] southEntryPatrol;
	[SerializeField] private Transform westEntrySpawn;
	[SerializeField] private Transform[] westEntryPatrol;
	[SerializeField] private Transform entryOverview;

	[Header("맵 변경 확인")]
	[SerializeField] private Transform centralSpawn;
	[SerializeField] private Transform centralGoal;
	[SerializeField] private Transform westGapSpawn;
	[SerializeField] private Transform[] westGapPatrol;
	[SerializeField] private Transform westGapCover;
	[SerializeField] private Transform westGapOpening;

	[Header("적 배치 디버그")]
	[SerializeField] private Trial deploymentTrial;
	[SerializeField] private DeploymentEnemies deploymentEnemies = DeploymentEnemies.All;
	[SerializeField] private DeploymentStart deploymentStart;
	[SerializeField] private bool deploymentSoloDrive = true;
	[SerializeField, Range(.1f, 1f)] private float soloLever = .5f;
	[SerializeField, Min(1f)] private float deploymentHP = 300f;
	[SerializeField] private bool deploymentInvulnerable = true;
	[SerializeField] private bool deploymentMinimap = true;
	[SerializeField] private DeploymentSlot[] deployment;
	[SerializeField] private Transform deploymentTiger;
	[SerializeField] private Transform deploymentCorner;
	[SerializeField] private Transform deploymentCover;
	[SerializeField] private Transform deploymentGoal;
	[SerializeField] private Transform deploymentTop;
	[SerializeField] private Camera minimapCamera;
	[SerializeField, Min(1f)] private float topHalfWidth = 145f;
	[SerializeField, Min(1f)] private float topHalfDepth = 132f;

	[Header("임무 · 남쪽 통로")]
	[SerializeField] private Transform missionStart;
	[SerializeField] private BoxCollider missionEntry;
	[Tooltip("복귀 구역의 로컬 +Z 면은 시가지 쪽, -Z 면은 바깥쪽을 향하게 둡니다.")]
	[SerializeField] private BoxCollider missionExit;
	[SerializeField] private Transform missionGoal;
	[SerializeField] private TankHealth missionTargetPrefab;
	[Tooltip("Scene 뷰에서 지휘관 전차를 바라보는 주행 시험 위치")]
	[SerializeField] private Transform missionFiring;
	[SerializeField] private bool missionInvulnerable;
	[SerializeField] private string missionEntryText = "시가지 진입";
	[SerializeField] private string missionTargetText = "지휘관 전차 격파";
	[SerializeField] private string missionReturnText = "진입 통로로 복귀";

	public const int DeploymentCount = 4;
	private const double EntryDelay = 4d;
	private static readonly string[] DeploymentNames = { "A", "B", "C", "D" };
	private TankAI[] deployed = Array.Empty<TankAI>();
	private DeploymentState deploymentState;
	private NetworkRunner deploymentRunner;
	private Guid deploymentId;
	private double deploymentAt;
	private double deploymentDuration;
	private TankMotor playerMotor;
	private bool soloArmed;
	private CarentanTrialLog trialLog;
	private string trialEnd;

	private TankAI enemy;
	private TankAI westEnemy;
	private Transform observedHull;
	private bool entryStarted;
	private bool showOverview;
	private bool showTop;
	private double westEntryAt = -1d;
	private int patrolIndex = -1;
	private AudioListener followAudio;
	private Layout loadedLayout;
	private NetworkTransform playerMotion;
	private Rigidbody playerBody;
	private CarentanMission mission;
	private TankGun playerGun;
	private CommanderMapView commanderMap;
	private MissionAnnouncement missionAnnouncement;
	private readonly HashSet<Rigidbody> registeredTanks = new();
	private readonly List<Collider> tankColliders = new();
	private readonly List<StreetPropLifetime> openProps = new();

#if UNITY_EDITOR
	public CarentanComparison Comparison { get; private set; }
#endif

	public TankAI Enemy => enemy;
	public TankAI WestEnemy => IsWestOnly ? enemy : westEnemy;
	public bool IsWestOnly => layout == Layout.EntryWest;
	public bool IsEntryTest => layout is Layout.EntrySouth or Layout.EntryWest or Layout.EntryStaggered or Layout.EntryTogether;
	public bool HasWestOrder => westEntryAt >= 0d;
	public double WestWait => HasWestOrder && enemy != null && enemy.Runner != null
		? System.Math.Max(0d, westEntryAt - enemy.Runner.SimulationTime) : 0d;
	public bool CanStartEntry => IsEntryTest && CanStartMarket && !entryStarted
		&& PlayerHealth != null && !PlayerHealth.Destroyed;

	public TankHealth PlayerHealth { get; private set; }
	public bool IsSouthEntry => loadedLayout == Layout.SouthEntry;
	public bool IsManeuverTest => loadedLayout is Layout.ShotBlock or Layout.RearOpen or Layout.RearBlocked;
	public bool IsCentralDrive => layout == Layout.CentralDrive;
	public bool IsWestGap => layout == Layout.WestGap;
	public bool IsDeployment => layout == Layout.Deployment;
	public bool IsMission => layout == Layout.Mission || IsDeployment && deploymentTrial == Trial.Mission;
	public bool IsTrial => IsDeployment || IsMission;
	public bool MissionReady => loadedLayout == Layout.Mission && playerBody != null
		&& MissionTarget != null && MissionTarget.IsReady
		&& sceneLink != null && sceneLink.IsReady;
	public CarentanMission.Phase MissionPhase => mission != null ? mission.CurrentPhase : CarentanMission.Phase.Preparing;
	public string MissionObjective => MissionPhase switch
	{
		CarentanMission.Phase.EnterTown => missionEntryText,
		CarentanMission.Phase.DestroyTarget => missionTargetText,
		CarentanMission.Phase.ReturnSouth => missionReturnText,
		CarentanMission.Phase.Succeeded => "임무 성공",
		CarentanMission.Phase.Failed => "임무 실패",
		_ => "임무 준비 중"
	};
	public TankHealth MissionTarget { get; private set; }
	public string MissionError { get; private set; }
	internal string MissionEntryText => missionEntryText;
	internal string MissionTargetText => missionTargetText;
	internal string MissionReturnText => missionReturnText;
#if UNITY_EDITOR
	public Vector3 MissionTigerCenter => playerBody.worldCenterOfMass;
	public TankAI MissionGuard { get; private set; }
	public bool MissionEntrySkipped => mission != null && mission.EntrySkipped;
#endif
	public bool CanObserve => followCamera != null && sceneLink != null && sceneLink.IsReady;
	public Transform DeploymentPoint => deploymentStart switch
	{
		DeploymentStart.SouthCorner => deploymentCorner,
		DeploymentStart.WestGap => westGapCover,
		_ => deploymentTiger
	};
	public Transform DeploymentCover => deploymentCover;
	public Transform DeploymentGoal => deploymentGoal;
	public bool DeploymentStarted => deploymentState == DeploymentState.Running;
	public bool DeploymentStopped => deploymentState == DeploymentState.Stopped;
	public bool CanRestartTrial => IsTrial && sceneLink != null
		&& sceneLink.Session != null && sceneLink.Session.IsLocalSession;
	public bool TrialSoloDrive => deploymentSoloDrive && CanRestartTrial;
	public bool TrialInvulnerable => CanRestartTrial && (IsMission ? missionInvulnerable : deploymentInvulnerable);
	public float DeploymentVirtualHP => trialLog?.VirtualHP ?? (PlayerHealth != null ? PlayerHealth.CurrentHP : 0f);
	public int DeploymentBlockedHits => trialLog?.BlockedHits ?? 0;
	public double DeploymentVirtualDestroyedAt => trialLog?.VirtualDestroyedAt ?? -1d;
	public string DeploymentLogPath { get; private set; }
	public static string TrialLogDirectory => CarentanTrialLog.DirectoryPath;
	public double DeploymentSeconds => DeploymentStarted && deploymentRunner != null && deploymentRunner.IsRunning
		? deploymentRunner.SimulationTime - deploymentAt : deploymentDuration;
	public string DeploymentError { get; private set; } = "";
	public TankSceneLink.Stage SceneStage => sceneLink != null ? sceneLink.CurrentStage : TankSceneLink.Stage.Idle;
	public string SceneError => sceneLink != null ? sceneLink.LastError ?? sceneLink.Session?.LastError : null;

	public bool CanStartMarket => loadedLayout != Layout.Road && sceneLink != null && sceneLink.IsReady
		&& enemy != null && enemy.CanAct;
	public bool CanStartCentralDrive => IsCentralDrive && CanStartMarket && enemy.MoveStatus != TankAI.MoveState.Moving;
	private bool CanUseRoadKeys => !IsEntryTest && !IsCentralDrive && !IsWestGap && !IsTrial;

	public bool CanStartDeployment
	{
		get
		{
			if (!IsDeployment || IsMission || deploymentState != DeploymentState.Ready || sceneLink == null || !sceneLink.IsReady
				|| PlayerHealth == null || PlayerHealth.Destroyed) return false;

			for (int i = 0; i < DeploymentCount; i++)
			{
				if (!IsDeploymentSelected(i)) continue;

				TankAI tank = GetDeployed(i);
				if (tank == null || !tank.CanAct || tank.Combat == null) return false;
			}

			return true;
		}
	}

	public bool IsDeploymentSelected(int index) => (uint)index < DeploymentCount
		&& (IsMission || ((int)deploymentEnemies & (1 << index)) != 0);

	public TankAI GetDeployed(int index)
	{
		if ((uint)index >= DeploymentCount || index >= deployed.Length) return null;

		TankAI tank = deployed[index];
		return tank != null && tank.Object != null && tank.Object.IsValid ? tank : null;
	}

	private void Awake()
	{
		if (followCamera != null) followCamera.TryGetComponent(out followAudio);

#if UNITY_EDITOR
		int run = CarentanComparison.RunIndex;
		if (run >= 0 && run < CarentanComparison.RunCount && gameObject.scene.path == CarentanComparison.ScenePath
			&& sceneLink != null && sceneLink.Session != null && sceneLink.Session.IsLocalSession)
		{
			layout = Layout.Deployment;
			deploymentTrial = Trial.Combat;
			deploymentEnemies = DeploymentEnemies.A;
			deploymentStart = DeploymentStart.SouthCorner;
			deploymentHP = CarentanComparison.StartHP;
			deploymentInvulnerable = false;
			deploymentMinimap = false;
			Comparison = new CarentanComparison(this, sceneLink, run);
		}
#endif
	}

	private void Start()
	{
		if (IsMission) GameRecord.Current.SetMissions(missionEntryText, missionTargetText, missionReturnText);
	}

	private void OnEnable()
	{
		if (sceneLink == null) return;
		if (director != null) director.Enabled += ResumeDirector;
		sceneLink.StageChanged += OnStageChanged;
		if (sceneLink.IsReady) OnStageChanged(TankSceneLink.Stage.Ready);
	}

	private void OnStageChanged(TankSceneLink.Stage stage)
	{
		if (stage != TankSceneLink.Stage.Ready)
		{
			UnbindScene();
			StopPatrol();
			if (IsTrial)
			{
				ClearSoloLevers();
				StopFollowing();
			}
			return;
		}

		sceneLink.Interior.Mode.SetMode(TankTestMode.Mode.Interior);
		NetworkRunner runner = sceneLink.Session.Runner;
		TankControl player = sceneLink.Session.tankControl;
		if (IsMission && player != null && player.TryGetComponent(out mission))
		{
			if (runner != null && runner.IsServer && playerGun == null && player.TryGetComponent(out playerGun))
				playerGun.ImpactTraced += OnPlayerImpact;

			commanderMap = sceneLink.Interior.CommanderMap;
			if (commanderMap != null)
				commanderMap.Bind(this, minimapCamera, player.transform, groundMask, runner, mission.Runner,
					player.GetComponent<TankPingSync>());

			missionAnnouncement = sceneLink.Interior.Announcement;
			if (missionAnnouncement != null && mission.Runner != null)
				missionAnnouncement.Bind(mission.Runner, CarentanMission.DescribeChange);
		}
		if (runner == null || !runner.IsServer || enemy != null) return;

		player.TryGetComponent(out TankHealth health);
		PlayerHealth = health;
		if (player.TryGetComponent(out TankGroundProbe ground)) ground.SetGroundMask(groundMask);
		RegisterTank(player.gameObject);
		if (IsMission)
		{
			PrepareMission(runner, player);
			return;
		}

		if (IsDeployment)
		{
			PrepareDeployment(runner, player);
			return;
		}

		Transform spawn = layout switch
		{
			Layout.EntryWest => westEntrySpawn,
			Layout.EntrySouth or Layout.EntryStaggered or Layout.EntryTogether => southEntrySpawn,
			Layout.Road => enemySpawn,
			Layout.SouthEntry => southSpawn,
			Layout.ShotBlock or Layout.RearOpen or Layout.RearBlocked => maneuverSpawn,
			Layout.CentralDrive => centralSpawn,
			Layout.WestGap => westGapSpawn,
			_ => marketSpawn
		};
		Transform target = layout switch
		{
			Layout.EntrySouth or Layout.EntryWest or Layout.EntryStaggered or Layout.EntryTogether => entryTiger,
			Layout.MarketNear => nearTarget,
			Layout.MarketFar => farTarget,
			Layout.SouthEntry => southPlayerStart,
			Layout.ShotBlock => blockedShotTarget,
			Layout.RearOpen or Layout.RearBlocked => closeTarget,
			Layout.WestGap => westGapCover,
			_ => null
		};
		bool needsTarget = layout is not (Layout.Road or Layout.MarketPatrol or Layout.CentralDrive);
		if (spawn == null || needsTarget && !CanPlaceTiger(player, target))
		{
			Debug.LogError("[Carentan] Missing or unavailable tank placement.", this);
			return;
		}

		enemy = SpawnEnemy(runner, spawn);
		if (enemy != null)
		{
			if (shotObstacle != null) shotObstacle.SetActive(layout == Layout.ShotBlock);
			if (rearObstacle != null) rearObstacle.SetActive(layout == Layout.RearBlocked);
			if (needsTarget) PlaceTiger(target);

			loadedLayout = layout;
			return;
		}

		Debug.LogError("Carentan could not start the Sherman in NavMesh mode.", this);
	}

	private bool CanPlaceTiger(TankControl player, Transform point)
	{
		return point != null && PlayerHealth != null && player.TryGetComponent(out playerMotion)
			&& player.TryGetComponent(out playerBody) && playerMotion.HasStateAuthority;
	}

	private void PrepareMission(NetworkRunner runner, TankControl player)
	{
		if (loadedLayout == Layout.Mission && MissionTarget != null && MissionTarget.IsReady
			&& MissionTarget.Runner == runner)
		{
			ResumeRound();
			return;
		}

		if (mission == null || !mission.IsSpawned)
		{
			ReportMissionError("Tiger에 연결된 CarentanMission과 NetworkObject를 확인하세요.");
			return;
		}

		if (!CanPlaceTiger(player, missionStart) || missionGoal == null || missionTargetPrefab == null
			|| !IsMissionZone(missionEntry) || !IsMissionZone(missionExit) || missionEntry == missionExit)
		{
			ReportMissionError("Tiger 출발점, 표적 프리팹·위치와 활성화된 진입·복귀 트리거를 확인하세요.");
			return;
		}

		string error = CheckDeploymentSlots();
		if (error != null)
		{
			ReportMissionError(error);
			return;
		}

		bool healthApplied = CanRestartTrial
			? ApplyTrialHealth()
			: !missionInvulnerable || PlayerHealth.TrySetInvulnerable(true);
		if (!healthApplied)
		{
			ReportMissionError("Tiger의 시험 체력 설정을 적용하지 못했습니다.");
			return;
		}

		if (!TrySpawnMissionTarget(runner)) return;

		MissionTarget.TryGetComponent(out TankAI guard);
#if UNITY_EDITOR
		MissionGuard = guard;
#endif
		error = SpawnDeployment(runner, guard);
		if (error == null)
		{
			BeginRound(runner);
			error = StartDeployedPatrols();
		}

		if (error != null)
		{
			EndRound();
			DespawnDeployment(runner);
			runner.Despawn(MissionTarget.Object);
			MissionTarget = null;
#if UNITY_EDITOR
			MissionGuard = null;
#endif
			ReportMissionError(error);
			return;
		}

		PlaceTrialTiger(player, missionStart);
		loadedLayout = Layout.Mission;
		if (player.TryGetComponent(out TankPingSync pings)) pings.Clear();
		mission.Begin(missionEntry, missionExit, MissionTarget);
		MissionError = null;
	}

	private bool TrySpawnMissionTarget(NetworkRunner runner)
	{
		if (MissionTarget != null && MissionTarget.IsReady && MissionTarget.Runner == runner) return true;

		TankHealth target;
		NetworkSpawnStatus status;
		try
		{
			status = runner.TrySpawn(missionTargetPrefab, out target, missionGoal.position, missionGoal.rotation);
		}
		catch (InvalidOperationException error)
		{
			ReportMissionError($"지휘관 전차를 배치하지 못했습니다. ({error.Message})");
			return false;
		}

		if (status != NetworkSpawnStatus.Spawned)
		{
			ReportMissionError($"지휘관 전차를 배치하지 못했습니다. ({status})");
			return false;
		}

		MissionTarget = target;
		RegisterTank(target.gameObject);
		return true;
	}

	private void ReportMissionError(string message)
	{
		MissionError = message;
		Debug.LogError($"[Carentan] {message}", this);
	}

	private static bool IsMissionZone(BoxCollider zone) => zone != null && zone.enabled
		&& zone.gameObject.activeInHierarchy && zone.isTrigger;

	private void PrepareDeployment(NetworkRunner runner, TankControl player)
	{
		if (loadedLayout == Layout.Deployment) return;

		Transform start = DeploymentPoint;
		if (!CanPlaceTiger(player, start))
		{
			ReportDeploymentError("Tiger 전차 또는 선택한 출발점이 연결되지 않았습니다.");
			return;
		}

		string error = CheckDeploymentSlots();
		if (error != null)
		{
			ReportDeploymentError(error);
			return;
		}

		if (!ApplyTrialHealth())
		{
			ReportDeploymentError("Tiger의 시험 체력 설정을 적용하지 못했습니다.");
			return;
		}

		error = SpawnDeployment(runner);
		if (error != null)
		{
			DespawnDeployment(runner);
			ReportDeploymentError(error);
			return;
		}

		PlaceTrialTiger(player, start);
		deploymentRunner = runner;
		deploymentState = DeploymentState.Ready;
		loadedLayout = Layout.Deployment;
		DeploymentError = "";
	}

	private string CheckDeploymentSlots()
	{
		if (!IsMission && (deploymentEnemies & DeploymentEnemies.All) == DeploymentEnemies.None) return null;
		if (deployment == null || deployment.Length != DeploymentCount || enemyPrefab == null)
			return "적 배치 슬롯 또는 전차 프리팹이 연결되지 않았습니다.";

		for (int i = 0; i < DeploymentCount; i++)
		{
			if (!IsDeploymentSelected(i)) continue;

			DeploymentSlot slot = deployment[i];
			if (slot == null || slot.Spawn == null || slot.Waypoints == null || slot.Waypoints.Length == 0
				|| !Array.TrueForAll(slot.Waypoints, point => point != null))
				return $"{DeploymentNames[i]}의 시작점 또는 경유점이 빠졌습니다.";
		}

		return null;
	}

	private string SpawnDeployment(NetworkRunner runner, TankAI extra = null)
	{
		deployed = new TankAI[DeploymentCount + (extra != null ? 1 : 0)];
		if (extra != null) deployed[DeploymentCount] = extra;

		for (int i = 0; i < DeploymentCount; i++)
		{
			if (!IsDeploymentSelected(i)) continue;

			TankAI tank = SpawnEnemy(runner, deployment[i].Spawn);
			deployed[i] = tank;
			if (tank == null || tank.Combat == null)
				return $"{DeploymentNames[i]} 전차를 생성하지 못했습니다.";

			tank.name = "Sherman " + DeploymentNames[i];
		}

		return null;
	}

	private void DespawnDeployment(NetworkRunner runner)
	{
		for (int i = 0; i < DeploymentCount; i++)
		{
			TankAI tank = GetDeployed(i);
			if (tank != null && tank.Runner == runner) runner.Despawn(tank.Object);
			deployed[i] = null;
		}
	}

	private bool ApplyTrialHealth() => !CanRestartTrial || PlayerHealth.SetTrialHealth(deploymentHP, TrialInvulnerable);

	private void PlaceTrialTiger(TankControl player, Transform start)
	{
		if (shotObstacle != null) shotObstacle.SetActive(false);
		if (rearObstacle != null) rearObstacle.SetActive(false);
		PlaceTiger(start);
		player.TryGetComponent(out playerMotor);
		if (minimapCamera != null && minimapCamera.targetTexture != null)
			minimapCamera.aspect = (float)minimapCamera.targetTexture.width / minimapCamera.targetTexture.height;
	}

	private void ReportDeploymentError(string reason)
	{
		DeploymentError = reason;
		Debug.LogError("[Carentan] " + reason, this);
	}

	private TankAI SpawnEnemy(NetworkRunner runner, Transform spawn)
	{
		if (spawn == null) return null;

		if (runner.TrySpawn(enemyPrefab, out NetworkObject tank, spawn.position, spawn.rotation) != NetworkSpawnStatus.Spawned)
			return null;
		if (tank.TryGetComponent(out TankGroundProbe ground)) ground.SetGroundMask(groundMask);
		if (tank.TryGetComponent(out TankAI ai) && ai.SetMoveMode(TankAI.MoveMode.NavMesh))
		{
			RegisterTank(tank.gameObject);
			return ai;
		}

		runner.Despawn(tank);
		return null;
	}

	internal void RegisterTank(GameObject tank)
	{
		if (!tank.TryGetComponent(out Rigidbody body) || !registeredTanks.Add(body)) return;
		for (int i = tankColliders.Count - 1; i >= 0; i--)
			if (tankColliders[i] == null) tankColliders.RemoveAt(i);

		foreach (Collider collider in tank.GetComponentsInChildren<Collider>(true))
		{
			if (collider.isTrigger || collider.attachedRigidbody != body || tankColliders.Contains(collider)) continue;
			tankColliders.Add(collider);
			foreach (StreetPropLifetime prop in openProps)
				prop.IgnoreTank(collider);
		}
	}

	internal void OpenProp(StreetPropLifetime prop)
	{
		if (!openProps.Contains(prop)) openProps.Add(prop);
		foreach (Collider collider in tankColliders)
			prop.IgnoreTank(collider);
	}

	internal void ForgetProp(StreetPropLifetime prop) => openProps.Remove(prop);

	private void Update()
	{
#if UNITY_EDITOR
		if (Comparison != null) return;
#endif
		bool canDrive = enemy != null && sceneLink.IsReady;
		if (canDrive && HasWestOrder) UpdateWestEntry();

		Keyboard keys = Keyboard.current;
		if (keys != null && Application.isFocused)
		{
			if (IsDeployment && !IsMission)
			{
				if (keys.digit0Key.wasPressedThisFrame || keys.numpad0Key.wasPressedThisFrame) StartDeployment();
				else if (keys.digit9Key.wasPressedThisFrame || keys.numpad9Key.wasPressedThisFrame) StopDeployment();
				else if (keys.bKey.wasPressedThisFrame && DeploymentStarted && IsCabinView())
					trialLog?.MarkSpotted(playerBody.position);
			}
			else if (CanUseRoadKeys && (keys.digit7Key.wasPressedThisFrame || keys.numpad7Key.wasPressedThisFrame)) StartPatrol();
			else if (canDrive)
			{
				if (CanUseRoadKeys && (keys.digit8Key.wasPressedThisFrame || keys.numpad8Key.wasPressedThisFrame)) MoveOffRoad();
				else if (keys.digit9Key.wasPressedThisFrame || keys.numpad9Key.wasPressedThisFrame) StopPatrol();
				else if (keys.digit0Key.wasPressedThisFrame || keys.numpad0Key.wasPressedThisFrame) StartMarketCombat();
				else if (keys.f5Key.wasPressedThisFrame) FollowEnemy();
			}
		}

		if (!canDrive || patrolIndex < 0 || enemy.MoveStatus == TankAI.MoveState.Moving) return;
		if (enemy.MoveStatus != TankAI.MoveState.Arrived)
		{
			Debug.LogWarning($"Carentan Sherman stopped on the way to {patrol[patrolIndex].name}: {enemy.MoveFailure}", this);
			patrolIndex = -1;
			return;
		}

		Debug.Log($"Carentan Sherman arrived at {patrol[patrolIndex].name}.", this);
		if (++patrolIndex == patrol.Length) patrolIndex = -1;
		else MovePatrol();
	}

	public void StartDeployment()
	{
		if (!CanStartDeployment) return;

		deploymentState = DeploymentState.Running;
		BeginRound(deploymentRunner);
		if (CanRestartTrial)
			trialLog = new CarentanTrialLog(deploymentRunner, PlayerHealth, deployed, DeploymentPoint,
				deploymentCover, deploymentGoal, TrialInvulnerable, deploymentAt);

		string error = StartDeployedPatrols();
		if (error != null)
		{
			StopDeployment();
			ReportDeploymentError(error);
			return;
		}

		DeploymentError = "";
	}

	private void BeginRound(NetworkRunner runner)
	{
		deploymentRunner = runner;
		deploymentAt = runner.SimulationTime;
		deploymentId = Guid.NewGuid();
		ResumeRound();
	}

	private void ResumeRound()
	{
		if (deploymentId == Guid.Empty || PlayerHealth == null || PlayerHealth.Destroyed) return;

		PlayerHealth.Died -= OnTigerDied;
		PlayerHealth.Died += OnTigerDied;
		ResumeDirector();
	}

	private void ResumeDirector()
	{
		if (director == null || deploymentId == Guid.Empty || !sceneLink.IsReady) return;
		director.Bind(deploymentRunner, deploymentId, deploymentAt, PlayerHealth, deployed);
	}

	private void EndRound()
	{
		deploymentId = Guid.Empty;
		if (PlayerHealth != null) PlayerHealth.Died -= OnTigerDied;
		if (director != null) director.Unbind();
	}

	private string StartDeployedPatrols()
	{
		for (int i = 0; i < DeploymentCount; i++)
		{
			if (!IsDeploymentSelected(i)) continue;
			if (!deployed[i].Combat.StartPatrol(deployment[i].Waypoints))
				return $"{DeploymentNames[i]}의 순찰·경계 명령을 시작하지 못했습니다.";
		}

		return null;
	}

	public void StopDeployment() => EndDeployment("stopped");

	private void OnTigerDied()
	{
		if (DeploymentStarted) EndDeployment("Tiger destroyed");
		else EndRound();
	}

	private void EndDeployment(string reason)
	{
		if (!DeploymentStarted) return;

		deploymentDuration = DeploymentSeconds;
		deploymentState = DeploymentState.Stopped;
		trialEnd = reason;

		ClearSoloLevers();
		for (int i = 0; i < DeploymentCount; i++) GetDeployed(i)?.StopActions();
		// StopActions can still publish combat and fire changes for the final report.
		EndRound();
	}

	private void FinishTrialLog()
	{
		if (trialEnd == null || trialLog == null) return;
		DeploymentLogPath = trialLog.Finish(trialEnd, deploymentDuration);
		trialEnd = null;
	}

	private bool IsCabinView() => sceneLink != null && sceneLink.IsReady
		&& sceneLink.Interior.Mode.IsInterior && !sceneLink.Interior.Mode.IsObserving;

#if UNITY_EDITOR
	private void FixedUpdate() => Comparison?.Step();

	public void PlaceMissionTiger()
	{
		if (!MissionReady || missionFiring == null || PlayerHealth == null || PlayerHealth.Destroyed
			|| playerMotion == null || !playerMotion.HasStateAuthority) return;

		ClearSoloLevers();
		PlaceTiger(missionFiring);
		mission.SkipEntryForShot();
	}

	internal void SetTrialLevers(Vector2 levers)
	{
		if (DeploymentStarted && IsCabinView() && playerMotor != null && playerMotor.CanDriveSolo)
			playerMotor.SetSoloLevers(levers);
		else ClearSoloLevers();
	}
#endif

	private void UpdateSoloLevers()
	{
#if UNITY_EDITOR
		if (Comparison != null) return;
#endif
		if (playerMotor == null) return;

		Keyboard keys = Keyboard.current;
		bool running = IsMission ? MissionReady && PlayerHealth != null && !PlayerHealth.Destroyed : DeploymentStarted;
		if (!running || !TrialSoloDrive || !Application.isFocused || keys == null
			|| !IsCabinView() || !playerMotor.CanDriveSolo)
		{
			ClearSoloLevers();
			return;
		}

		bool forward = keys.wKey.isPressed;
		bool reverse = keys.sKey.isPressed;
		bool left = keys.aKey.isPressed;
		bool right = keys.dKey.isPressed;
		if (!soloArmed)
		{
			soloArmed = !(forward || reverse || left || right);
			return;
		}

		int drive = (forward ? 1 : 0) - (reverse ? 1 : 0);
		int turn = (right ? 1 : 0) - (left ? 1 : 0);
		playerMotor.SetSoloLevers(new Vector2(Mathf.Clamp(drive + turn, -1, 1),
			Mathf.Clamp(drive - turn, -1, 1)) * soloLever);
	}

	private void ClearSoloLevers()
	{
		soloArmed = false;
		if (playerMotor != null) playerMotor.SetSoloLevers(Vector2.zero);
	}

	private void OnApplicationFocus(bool focused)
	{
#if UNITY_EDITOR
		if (Comparison != null) return;
#endif
		if (!focused) ClearSoloLevers();
	}

	[ContextMenu("Start Sherman Patrol")]
	private void StartPatrol()
	{
		if (!Application.isPlaying || !CanUseRoadKeys) return;
		if (enemy == null || !sceneLink.IsReady)
		{
			Debug.LogWarning($"Carentan Sherman is not ready for patrol. Scene stage: {sceneLink.CurrentStage}.", this);
			return;
		}
		if (patrol.Length == 0)
		{
			Debug.LogWarning("Carentan Sherman has no patrol waypoints.", this);
			return;
		}

		StopPatrol();
		patrolIndex = 0;
		MovePatrol();
		FollowEnemy();
	}

	public void StartMarketCombat()
	{
		if (IsEntryTest)
		{
			StartEntry();
			return;
		}

		if (IsCentralDrive)
		{
			StartCentralDrive();
			return;
		}

		if (!CanStartMarket)
		{
			Debug.LogWarning("[Carentan] Select a market layout before entering Play Mode and wait for the host.", this);
			return;
		}

		if (PlayerHealth != null && PlayerHealth.Destroyed)
		{
			Debug.LogWarning("[Carentan] Restart Play Mode to reset the destroyed Tiger.", this);
			return;
		}

		TankCombat combat = enemy.Combat;
		if (combat == null || combat.State != TankCombat.CombatState.Idle) return;
		Transform[] points = loadedLayout switch
		{
			Layout.SouthEntry => southPatrol,
			Layout.ShotBlock or Layout.RearOpen or Layout.RearBlocked => maneuverPatrol,
			Layout.WestGap => westGapPatrol,
			_ => marketPatrol
		};
		if (!combat.StartPatrol(points))
		{
			Debug.LogWarning("[Carentan] The Sherman could not start the market patrol. Check its sensor and waypoints.", this);
			return;
		}

		patrolIndex = -1;
		Debug.Log($"[Carentan] {loadedLayout}: market patrol started at {enemy.transform.position:F2}.", this);
		if (IsSouthEntry) StopFollowing();
		else FollowEnemy();
	}

	private void StartCentralDrive()
	{
		if (!CanStartCentralDrive) return;
		if (centralGoal == null || !enemy.MoveTo(centralGoal.position))
		{
			Debug.LogWarning($"[Carentan Map] Central drive could not start. {enemy.MoveBlockReason}", this);
			return;
		}

		Debug.Log($"[Carentan Map] Central drive to {centralGoal.position:F2}.", this);
		FollowEnemy();
	}

	private void StartEntry()
	{
		if (!CanStartEntry) return;

		bool needsWest = layout is Layout.EntryTogether or Layout.EntryStaggered;
		if (needsWest && westEntrySpawn == null)
		{
			Debug.LogError("[Carentan Entry] Missing west spawn.", this);
			return;
		}

		if (enemy.Combat == null || !enemy.Combat.StartPatrol(IsWestOnly ? westEntryPatrol : southEntryPatrol))
		{
			Debug.LogError("[Carentan Entry] First Sherman could not start its route.", this);
			return;
		}

		entryStarted = true;
		enemy.name = IsWestOnly ? "Sherman - West" : "Sherman - South";
		Debug.Log($"[Carentan Entry] {layout}: {enemy.name} departed.", enemy);

		if (layout == Layout.EntryStaggered) westEntryAt = enemy.Runner.SimulationTime + EntryDelay;
		else if (layout == Layout.EntryTogether) StartWestEntry();

		ObserveOverview();
	}

	private void UpdateWestEntry()
	{
		if (PlayerHealth == null || PlayerHealth.Destroyed)
		{
			westEntryAt = -1d;
			Debug.Log("[Carentan Entry] West departure cancelled: Tiger destroyed.", this);
			return;
		}

		if (enemy.Runner.SimulationTime >= westEntryAt) StartWestEntry();
	}

	private void StartWestEntry()
	{
		westEntryAt = -1d;
		NetworkRunner runner = enemy.Runner;
		westEnemy = SpawnEnemy(runner, westEntrySpawn);
		if (westEnemy != null && westEnemy.Combat != null && westEnemy.Combat.StartPatrol(westEntryPatrol))
		{
			westEnemy.name = "Sherman - West";
			Debug.Log("[Carentan Entry] Sherman - West departed.", westEnemy);
			return;
		}

		if (westEnemy != null) runner.Despawn(westEnemy.Object);
		westEnemy = null;
		StopPatrol();
		Debug.LogError("[Carentan Entry] West Sherman could not start its route.", this);
	}

	public void MoveSouthTiger(bool exposed)
	{
		if (IsSouthEntry) MoveTestTiger(exposed ? southContact : southCover);
	}

	public void MoveWestGapTiger(bool exposed)
	{
		Transform point = exposed ? westGapOpening : westGapCover;
		if (IsWestGap) MoveTestTiger(point);
#if UNITY_EDITOR
		else if (IsDeployment && !IsMission && DeploymentStarted && CanRestartTrial
			&& point != null && playerMotion != null && playerMotion.HasStateAuthority
			&& playerBody != null && PlayerHealth != null && !PlayerHealth.Destroyed)
			PlaceTiger(point);
#endif
	}

	private void MoveTestTiger(Transform point)
	{
		if (!CanStartMarket || point == null || playerMotion == null || playerBody == null
			|| !playerMotion.HasStateAuthority || PlayerHealth == null || PlayerHealth.Destroyed) return;

		PlaceTiger(point);
		Debug.Log($"[Carentan] Tiger at {point.name} {point.position:F2}.", this);
	}

	private void PlaceTiger(Transform point)
	{
		playerMotion.Teleport(point.position, point.rotation);
		playerBody.position = point.position;
		playerBody.rotation = point.rotation;
		playerBody.linearVelocity = playerBody.angularVelocity = Vector3.zero;
		Physics.SyncTransforms();
	}

	private void FollowEnemy() => ObserveEnemy(enemy);

	public void ObserveEnemy(TankAI tank)
	{
		if (tank != null) ObserveHull(tank.transform);
	}

	public void ObserveTiger()
	{
		if (PlayerHealth != null) ObserveHull(PlayerHealth.transform);
	}

	public void ObserveMissionTarget()
	{
		if (MissionReady) ObserveHull(MissionTarget.transform);
	}

	private void ObserveHull(Transform hull)
	{
		if (!CanObserve || !sceneLink.Interior.Mode.TryObserve(followCamera, followAudio)) return;

		ClearSoloLevers();
		showTop = false;
		showOverview = false;
		observedHull = hull;
		followCamera.orthographic = false;
		PlaceCamera(hull);
	}

	public void ObserveOverview()
	{
		if (!CanObserve || entryOverview == null || !sceneLink.Interior.Mode.TryObserve(followCamera, followAudio)) return;

		ClearSoloLevers();
		showTop = false;
		showOverview = true;
		observedHull = null;
		followCamera.orthographic = false;
		followCamera.transform.SetPositionAndRotation(entryOverview.position, entryOverview.rotation);
	}

	public void ObserveDeploymentTop()
	{
		if (!IsTrial || !CanObserve || deploymentTop == null
			|| !sceneLink.Interior.Mode.TryObserve(followCamera, followAudio)) return;

		ClearSoloLevers();
		showTop = true;
		showOverview = true;
		observedHull = null;
		followCamera.transform.SetPositionAndRotation(deploymentTop.position, deploymentTop.rotation);
		followCamera.orthographic = true;
		FitDeploymentTop();
	}

	public void ReturnToCabin()
	{
		if (!CanObserve) return;

		StopFollowing();
		sceneLink.Interior.Mode.SetMode(TankTestMode.Mode.Interior);
	}

	private void LateUpdate()
	{
		UpdateMinimap();
		if (IsTrial)
		{
			UpdateSoloLevers();
			if (DeploymentStarted && trialLog != null)
			{
				bool driving = playerMotor != null && (playerMotor.LeftInput != 0f || playerMotor.RightInput != 0f);
				trialLog.TrackPosition(playerBody.position, driving);
			}
			FinishTrialLog();
		}

		if (followCamera == null || !followCamera.enabled) return;
		if (showTop) FitDeploymentTop();
		if (showOverview) return;

		if (observedHull != null && observedHull.gameObject.activeInHierarchy) PlaceCamera(observedHull);
		else StopFollowing();
	}

	private void FitDeploymentTop()
	{
		followCamera.orthographicSize = Mathf.Max(topHalfDepth, topHalfWidth / Mathf.Max(.01f, followCamera.aspect));
	}

	private bool ShowDebugMinimap => IsTrial && deploymentMinimap && CanObserve
		&& (!IsMission || MissionReady) && !sceneLink.Interior.Mode.IsObserving;

	private void UpdateMinimap()
	{
		if (minimapCamera == null) return;
		bool visible = minimapCamera.targetTexture != null
			&& (ShowDebugMinimap || commanderMap != null && commanderMap.NeedsMap);
		if (minimapCamera.enabled != visible) minimapCamera.enabled = visible;
	}

	internal bool TryGetMissionPoint(out Vector3 point)
	{
		switch (MissionPhase)
		{
			case CarentanMission.Phase.EnterTown when missionEntry != null:
				point = missionEntry.bounds.center;
				return true;
			case CarentanMission.Phase.DestroyTarget when missionGoal != null:
				point = missionGoal.position;
				return true;
			case CarentanMission.Phase.ReturnSouth when missionExit != null:
				point = missionExit.bounds.center;
				return true;
			default:
				point = default;
				return false;
		}
	}

	private void OnPlayerImpact(TankGun gun, TankProjectile.Impact impact)
	{
		if (impact.DamageOutcome != TankHealth.DamageOutcome.Applied || impact.Before <= 0f || impact.After > 0f
			|| impact.Health == null || !impact.Health.CompareTag(TankTarget.EnemyTag)) return;

		mission.Runner.RecordKill();
	}

	private void UnbindScene()
	{
		if (DeploymentStarted) StopDeployment();
		if (director != null) director.Unbind();
		if (PlayerHealth != null) PlayerHealth.Died -= OnTigerDied;
		if (playerGun != null) playerGun.ImpactTraced -= OnPlayerImpact;
		playerGun = null;
		if (commanderMap != null) commanderMap.Unbind();
		commanderMap = null;
		if (missionAnnouncement != null) missionAnnouncement.Unbind();
		missionAnnouncement = null;
	}

	private GUIStyle mapLabel;
	private GUIStyle minimapTag;
	private GUIStyle minimapArrow;

	private void OnGUI()
	{
		if (Event.current.type != EventType.Repaint) return;
		if (commanderMap != null && commanderMap.IsOpen) return;
		if (!showTop || followCamera == null || !followCamera.enabled)
		{
			if (minimapCamera != null && minimapCamera.enabled && ShowDebugMinimap) DrawMinimap();
			return;
		}

		mapLabel ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
		mapLabel.fontSize = Mathf.Clamp(Screen.height / 65, 15, 22);
		mapLabel.normal.textColor = Color.white;

		if (PlayerHealth != null) DrawMapLabel(PlayerHealth.transform, "Tiger", mapLabel.fontSize * 3f);
		if (IsMission)
		{
			if (missionGoal != null) DrawMapLabel(missionGoal, "지휘관", mapLabel.fontSize * 4f);
			if (missionEntry != null) DrawMapLabel(missionEntry.transform, "진입", mapLabel.fontSize * 3f);
			if (missionExit != null) DrawMapLabel(missionExit.transform, "복귀", mapLabel.fontSize * 3f);
		}

		for (int i = 0; i < DeploymentCount; i++)
		{
			TankAI tank = GetDeployed(i);
			if (tank != null) DrawMapLabel(tank.transform, DeploymentNames[i], mapLabel.fontSize + 12f);
		}
	}

	private void DrawMapLabel(Transform hull, string label, float width)
	{
		Vector3 point = followCamera.WorldToScreenPoint(hull.position);
		if (point.z <= 0f || !followCamera.pixelRect.Contains(new Vector2(point.x, point.y))) return;

		float height = mapLabel.fontSize + 8f;
		GUI.Box(new Rect(point.x - width * .5f, Screen.height - point.y - height - 9f, width, height), label, mapLabel);
	}

	private void DrawMinimap()
	{
		RenderTexture texture = minimapCamera.targetTexture;
		if (texture == null || !texture.IsCreated()) return;

		float aspect = minimapCamera.aspect;
		float width = Mathf.Min(380f, Mathf.Min(Screen.width * .29f, Screen.height * .38f * aspect));
		float height = width / aspect;
		float margin = Mathf.Min(14f, Screen.width * .025f);
		var rect = new Rect(Screen.width - width - margin, Screen.height - height - margin, width, height);
		minimapTag ??= new GUIStyle(GUI.skin.box) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 12 };
		minimapArrow ??= new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontSize = 17, fontStyle = FontStyle.Bold };
		minimapTag.normal.textColor = minimapArrow.normal.textColor = Color.white;

		Color tint = GUI.color;
		GUI.color = new Color(.06f, .10f, .12f, .94f);
		GUI.DrawTexture(new Rect(rect.x - 2f, rect.y - 2f, rect.width + 4f, rect.height + 4f), Texture2D.whiteTexture);
		GUI.color = Color.white;
		GUI.DrawTexture(rect, texture);
		GUI.Box(new Rect(rect.center.x - 10f, rect.y + 2f, 20f, 18f), "N", minimapTag);

		DrawMinimapMarkers(rect);

		if (PlayerHealth != null && TryMinimapPoint(rect, PlayerHealth.transform.position, out Vector2 center))
		{
			center.x = Mathf.Clamp(center.x, rect.xMin + 11f, rect.xMax - 11f);
			center.y = Mathf.Clamp(center.y, rect.yMin + 11f, rect.yMax - 11f);
			Matrix4x4 matrix = GUI.matrix;
			GUI.color = new Color(.46f, 1f, 1f);
			GUIUtility.RotateAroundPivot(PlayerHealth.transform.eulerAngles.y, center);
			GUI.Label(new Rect(center.x - 11f, center.y - 11f, 22f, 22f), "▲", minimapArrow);
			GUI.matrix = matrix;
		}
		GUI.color = tint;
	}

	private void DrawMinimapMarkers(Rect rect)
	{
		if (IsMission)
		{
			bool destroyed = MissionTarget != null && MissionTarget.Destroyed;
			if (missionGoal != null) DrawMinimapTag(rect, missionGoal.position, destroyed ? "파괴됨" : "지휘관", 44f,
				destroyed ? Color.gray : new Color(1f, .76f, .52f));
			if (missionEntry != null) DrawMinimapTag(rect, missionEntry.bounds.center, "진입", 32f, new Color(.75f, .92f, .70f));
			if (missionExit != null) DrawMinimapTag(rect, missionExit.bounds.center, "복귀", 32f, new Color(1f, .86f, .62f));
			return;
		}

		if (deploymentGoal != null) DrawMinimapTag(rect, deploymentGoal.position, "목표", 36f, new Color(.75f, .92f, .70f));
		for (int i = 0; i < DeploymentCount; i++)
		{
			TankAI tank = GetDeployed(i);
			if (tank != null) DrawMinimapTag(rect, tank.transform.position, DeploymentNames[i], 20f, new Color(1f, .76f, .52f));
		}
	}

	private void DrawMinimapTag(Rect rect, Vector3 pos, string label, float width, Color tint)
	{
		if (!TryMinimapPoint(rect, pos, out Vector2 point)) return;

		GUI.color = tint;
		float x = Mathf.Clamp(point.x - width * .5f, rect.xMin, rect.xMax - width);
		float y = Mathf.Clamp(point.y - 9f, rect.yMin, rect.yMax - 18f);
		GUI.Box(new Rect(x, y, width, 18f), label, minimapTag);
	}

	private bool TryMinimapPoint(Rect rect, Vector3 pos, out Vector2 point)
	{
		Vector3 viewport = minimapCamera.WorldToViewportPoint(pos);
		point = new Vector2(rect.x + viewport.x * rect.width, rect.y + (1f - viewport.y) * rect.height);
		return viewport.z > 0f && rect.Contains(point);
	}

	private void PlaceCamera(Transform hull)
	{
		Vector3 forward = Vector3.ProjectOnPlane(hull.forward, Vector3.up).normalized;
		Vector3 origin = hull.position + Vector3.up * 4f;
		Vector3 offset = -forward * 8f + Vector3.up * 1.5f;
		Vector3 dir = offset.normalized;
		float distance = offset.magnitude;

		// Cast above the hull so the rear view can move in when it meets a building.
		if (Physics.SphereCast(origin, 0.25f, dir, out RaycastHit hit, distance,
			followCamera.cullingMask & Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
			distance = Mathf.Max(0f, hit.distance - 0.1f);

		Vector3 pos = origin + dir * distance;
		Vector3 lookAt = hull.position + Vector3.up * 1.6f + forward;
		followCamera.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos));
	}

	private void StopFollowing()
	{
		showTop = false;
		showOverview = false;
		observedHull = null;
		if (followCamera != null) followCamera.orthographic = false;
		if (sceneLink != null && sceneLink.Interior != null)
			sceneLink.Interior.Mode.StopObserving(followCamera);
	}

	private void MovePatrol()
	{
		Transform point = patrol[patrolIndex];
		if (!enemy.MoveTo(point.position))
		{
			Debug.LogWarning($"Carentan Sherman rejected the move to {point.name}. {enemy.MoveBlockReason}", this);
			patrolIndex = -1;
			return;
		}

		if (enemy.MoveStatus == TankAI.MoveState.Moving)
			Debug.Log($"Carentan Sherman moving to {point.name}.", this);
	}

	[ContextMenu("Request Off-road Destination")]
	private void MoveOffRoad()
	{
		if (!CanUseRoadKeys || enemy == null || !enemy.CanAct) return;

		StopPatrol();
		enemy.MoveTo(offRoad.position);
		Debug.Log($"Carentan off-road destination: {enemy.MoveStatus} {enemy.MoveFailure}", this);
	}

	[ContextMenu("Stop Sherman Patrol")]
	public void StopPatrol()
	{
		if (IsDeployment) StopDeployment();
		westEntryAt = -1d;
		if (westEnemy != null && (westEnemy.Combat == null || !westEnemy.Combat.CancelOrder())) westEnemy.StopActions();

		bool hadRoute = patrolIndex >= 0;
		patrolIndex = -1;
		if (enemy == null) return;

		if (enemy.Combat != null && enemy.Combat.CancelOrder()) return;
		if (hadRoute || enemy.MoveStatus != TankAI.MoveState.Idle || enemy.AttackStatus != TankAI.AttackState.Idle)
			enemy.StopActions();
	}

	private void OnDisable()
	{
#if UNITY_EDITOR
		Comparison?.Dispose();
#endif
		if (sceneLink != null) sceneLink.StageChanged -= OnStageChanged;
		if (director != null) director.Enabled -= ResumeDirector;
		UnbindScene();
		ClearSoloLevers();
		StopFollowing();
		StopPatrol();
		FinishTrialLog();
		if (minimapCamera != null) minimapCamera.enabled = false;
	}
}
