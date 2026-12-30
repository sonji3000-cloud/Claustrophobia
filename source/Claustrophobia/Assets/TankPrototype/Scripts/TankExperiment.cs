#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using Fusion;
using UnityEditor;
using UnityEngine;
using UnityEngine.AI;
using LogType = UnityEngine.LogType;
using Obj = UnityEngine.Object;
using State = TankCombat.CombatState;

// Editor-only version of the ReportLab experiment. The test scene starts the real Fusion host.
public sealed class TankExperiment : IDisposable
{
	[Serializable]
	public sealed class Settings
	{
		public string Name = "국소 교전";
		public int Total = 100, Near = 4, Seconds = 15, Repeats = 2;
		public float Radius = 27.4f, Offset = 66f;
		public bool Cycle, Surround;
		public bool PatrolLod = true;
		public bool EarlyExit, SkipDistant;
		public bool SensorTick;
		public bool Weapons = true;
		public bool Sensor = true, Combat = true, Report = true, Verify = true;
		public string Unity;
		public long Frequency;
		public bool SensorBySlot;
		public int EventBytes;

		public string Validate()
		{
			if (string.IsNullOrWhiteSpace(Name)) return "실험 이름을 입력하세요.";
			if (Total < 1 || Total > 100 || Near < 0 || Near > Total) return "전체 1~100대, 근접 0~전체 대수";
			if (!(Radius >= 20 && Radius <= 40)) return "근접 반경 20~40 m";
			if (!Surround && !(Offset >= 55 && Offset <= 78)) return "원거리 시작 X 55~78 m";
			if (Near > 50 && Radius != 27.4f) return "51대 이상 근접 배치 시 2층 시험대 반경은 27.4 m입니다.";
			if (Near >= 2 && 2 * Radius * Mathf.Sin(Mathf.PI / Math.Min(50, Near)) < 3.4f)
				return "근접 전차끼리 겹칩니다. 반경을 키우거나 대수를 줄이세요.";
			if (Seconds < 5 || Seconds > 60 || Seconds % 5 != 0 || Repeats < 1 || Repeats > 10)
				return "시간은 5초 단위로 5~60초, 반복은 1~10회까지 가능합니다.";
			return null;
		}

		// Interleave four radii. Leave enough waypoints for small groups to follow a circle.
		internal int RingSteps => Math.Max(12, (Total - Near + 3) / 4);

		internal int RingIndex(int slot)
		{
			int i = slot - Near;
			int step = i * RingSteps / (Total - Near);
			return 4 * step + i % 4;
		}

		internal Vector3 RingPoint(int index)
		{
			int band = index % 4;
			float angle = (index / 4 + band * .25f) * 360f / RingSteps;
			return Quaternion.Euler(0, angle, 0) * Vector3.forward * (50f + 30f * band);
		}

		// The preview and the spawned tanks use the same coordinates relative to the target.
		public Vector3 Position(int i)
		{
			if (Surround && i >= Near) return RingPoint(RingIndex(i));
			if (i >= Near) return new Vector3(Offset + 12 * (i % 10), 0, -28 + 17 * (i / 10));
			float angle = (i % 50) * (360f / Math.Min(50, Near));
			return Quaternion.Euler(0, angle, 0) * Vector3.forward * Radius + Vector3.up * (i < 50 ? 0 : 5.5f);
		}
	}

	private enum Phase { Scene, Host, Spawn, Bind, Measure, Finish }
	private const string Prefabs = "Assets/TankPrototype/Prefabs/";
	private static readonly Vector3 center = new(700, 0, 700);
	private static Vector3 Target => center + Vector3.up * 4.3f;
	internal static Action<TankDirector> BeforeTick;

	private readonly Settings config;
	private readonly string folder;
	private readonly LogType logLevel = Debug.unityLogger.filterLogType;
	private readonly StringBuilder periods = new("run\twindow\ttick\tseconds\tseen\tengaged\tpatrol\tmoving\tshooters\tfired\tevents\tsource\tmismatches\tparticipating\trecent_shooters\n");
	private readonly StringBuilder metrics = new("run\twindow\top\tcalls\tticks\tpeak_ticks\n");
	private readonly StringBuilder slots = new("run\twindow\tslot\tnear\tstart_x\tstart_z\tx\tz\tmoved\tstate\tsight\tmoving"
		+ "\tscans\tshots_total\tlast_scan\tlast_seen\tsensor_calls\tsensor_ticks\tsensor_peak_ticks"
		+ "\twait_skips\tdistant_skips\tparticipating\tlast_shot_tick\tfire_state\tevent_capacity\tengagement_target\n");
	private readonly StringBuilder events = new("run\twindow\tslot\tseq\ttick\tkind\tstate\tsight\tshot_id\ttarget_id\n");
	private readonly StringBuilder source = new("run\twindow\tslot\tseq\ttick\tkind\tstate\ttarget_id\tshot_id\n");

	private TankSensorTest test;
	private NetworkRunner runner;
	private NetworkObject prefab, player;
	private TankHealth target;
	private TankDirector director;
	private NavMeshDataInstance nav;
	private Transform[] points, rings;
	private Vector3[] origins;
	private TankAI[] tanks;
	private TankObserver[] observers;
	private Settings layout;
	private Phase phase;
	private double until;
	private int run, startTick;
	private string error;
	public string Progress { get; private set; } = "시험 장면 준비 중";

	public TankExperiment(Settings settings, string path)
	{
		config = settings;
		folder = path;
	}

	public bool Step()
	{
		if (error != null) throw new Exception(error);
		if (phase >= Phase.Spawn && (!runner || !runner.IsRunning)) throw new Exception("Fusion stopped");
		if (phase >= Phase.Spawn && runner.SimulationTime < until) return false;

		switch (phase)
		{
			case Phase.Scene:
				if (Time.frameCount < 15 || Time.timeSinceLevelLoad < .6f) break;
				test = Obj.FindAnyObjectByType<TankSensorTest>();
				if (!test || !test.isActiveAndEnabled) break;
				Debug.unityLogger.filterLogType = LogType.Error;
				Application.logMessageReceived += OnLog;
				test.StartTest();
				phase = Phase.Host;
				break;
			case Phase.Host:
				if (!test.IsRunning) break;
				Prepare();
				until = runner.SimulationTime + .3;
				phase = Phase.Spawn;
				break;
			case Phase.Spawn:
				Spawn();
				until = runner.SimulationTime + .45;
				phase = Phase.Bind;
				break;
			case Phase.Bind:
				Begin();
				phase = Phase.Measure;
				break;
			case Phase.Finish:
				foreach (var observer in observers) observer?.Detach();
				director.Unbind();
				foreach (var tank in tanks) runner.Despawn(tank.Object);
				if (run > 0) Save();
				if (run == config.Repeats) return true;
				run++;
				until = runner.SimulationTime + .42;
				phase = Phase.Spawn;
				break;
		}
		return false;
	}

	private void OnLog(string message, string stack, LogType type)
	{
		if (type == LogType.Exception || type == LogType.Assert || type == LogType.Error)
			error ??= message + "\n" + stack;
	}

	private void Prepare()
	{
		var first = test.Demo.Enemy;
		runner = first.Runner;
		if (!first.IsHost || !runner.IsServer || runner.GameMode != GameMode.Single || runner.DeltaTime != 1f / 64)
			throw new Exception("Fusion Single, 64 Hz required");
		test.EndTest();
		test.TargetA.gameObject.SetActive(false);
		test.TargetB.gameObject.SetActive(false);
		runner.Despawn(first.Object);

		prefab = AssetDatabase.LoadAssetAtPath<NetworkObject>(Prefabs + "EnemyTank-Sherman.prefab");
		var dummy = AssetDatabase.LoadAssetAtPath<NetworkObject>(Prefabs + "TankAINetworkTestTarget.prefab");
		player = runner.Spawn(dummy, Target, Quaternion.identity);
		target = player.GetComponent<TankHealth>();
		if (!target.SetTrialHealth(100000, true)) throw new Exception("Target health");
		director = new GameObject("Experiment Director").AddComponent<TankDirector>();
		director.Collected += OnCollect;
		BuildGround();
		points = new Transform[100];
		for (int i = 0; i < points.Length; i++) points[i] = new GameObject("Waypoint").transform;
		if (!config.Surround) return;

		rings = new Transform[4 * config.RingSteps];
		for (int i = 0; i < rings.Length; i++)
		{
			rings[i] = new GameObject("Ring waypoint").transform;
			rings[i].position = center + config.RingPoint(i);
		}
	}

	// Preserve the original two-level ReportLab rig for the full 100-tank warm-up.
	private void BuildGround()
	{
		var settings = NavMesh.GetSettingsByID(174295371);
		var list = new List<NavMeshBuildSource>();
		void Floor(Vector3 pos, Vector3 size)
		{
			list.Add(new NavMeshBuildSource
			{
				shape = NavMeshBuildSourceShape.Box, size = size,
				transform = Matrix4x4.TRS(pos, Quaternion.identity, Vector3.one)
			});
		}

		void Solid(Vector3 pos, Vector3 scale, Quaternion rot)
		{
			var obj = new GameObject("Ground");
			obj.transform.SetPositionAndRotation(pos, rot);
			obj.AddComponent<BoxCollider>().size = scale;
		}

		var floor = center + new Vector3(80, -.25f, 130);
		var dim = new Vector3(275, .5f, 365);
		if (config.Surround)
		{
			floor = center + Vector3.down * .25f;
			dim = new Vector3(320, .5f, 320);
		}
		Floor(floor, dim);
		Solid(floor, dim, Quaternion.identity);
		var upper = center + new Vector3(0, 5.35f, 0);
		Floor(upper, new Vector3(82, .3f, 82));
		for (int i = 0; i < 50; i++)
		{
			var rot = Quaternion.Euler(0, i * 7.2f, 0);
			Solid(upper + rot * Vector3.forward * 27.4f, new Vector3(4.6f, .3f, 12f), rot);
		}

		var bounds = new Bounds(floor + Vector3.up * 3, dim + new Vector3(7, 17.5f, 5));
		var data = NavMeshBuilder.BuildNavMeshData(settings, list, bounds, Vector3.zero, Quaternion.identity);
		if (!data || !(nav = NavMesh.AddNavMeshData(data)).valid) throw new Exception("NavMesh");
		Physics.SyncTransforms();
	}

	private void Spawn()
	{
		layout = run == 0 ? new Settings { Near = 100, Seconds = 5, PatrolLod = config.PatrolLod } : config;
		Progress = run == 0 ? "예열 5초 · 집계 제외" : $"{run} / {config.Repeats}회 · 배치 중";
		player.transform.position = Target;
		tanks = new TankAI[layout.Total];
		origins = new Vector3[tanks.Length];
		observers = new TankObserver[tanks.Length];

		for (int i = 0; i < tanks.Length; i++)
		{
			bool near = i < layout.Near;
			Vector3 pos = origins[i] = center + layout.Position(i);
			var rot = near ? Quaternion.LookRotation(center + Vector3.up * pos.y - pos) : Quaternion.identity;
			if (layout.Surround && !near)
				rot = Quaternion.LookRotation(rings[(layout.RingIndex(i) + 4) % rings.Length].position - pos);
			var obj = runner.Spawn(prefab, pos + Vector3.up * .02f, rot);
			var ai = tanks[i] = obj.GetComponent<TankAI>();
			if (!ai.IsHost || !ai.CanAct || !ai.Combat) throw new Exception($"Spawn {i}");
			points[i].position = pos + rot * Vector3.forward * (near ? .35f : 112f);
			ai.Sensor.ClearState();
		}
		Physics.SyncTransforms();
		if (TankTarget.Candidates.Count != tanks.Length + 1) throw new Exception("Target registry");
		File.AppendAllText(Path.Combine(folder, "run.log"),
			$"PlayMode={Application.isPlaying} scene={director.gameObject.scene.name} mode={runner.GameMode} Hz={1f / runner.DeltaTime} run={run} tanks={tanks.Length} near={layout.Near} targets=1\n");
	}

	private void Begin()
	{
		foreach (var tank in tanks)
		{
			tank.StopActions();
			tank.Sensor.ClearState();
			tank.Sensor.ScanCost = default;
			tank.Sensor.PatrolLod = config.PatrolLod;
			tank.Sensor.EarlyExit = config.PatrolLod && config.EarlyExit;
			tank.Sensor.SkipDistant = config.PatrolLod && config.SkipDistant;
			tank.Sensor.WaitSkips = tank.Sensor.DistantSkips = 0;
		}
		Physics.SyncTransforms();
		startTick = runner.Tick.Raw;
		director.Bind(runner, Guid.NewGuid(), runner.SimulationTime, target, tanks);
		if (director.Count != tanks.Length || !director.IsActive) throw new Exception("Registration");

		if (layout.Verify)
			for (int i = 0; i < tanks.Length; i++) observers[i] = new TankObserver(tanks[i], player.Id);
		if (layout.Cycle) BeforeTick = MoveTarget;
		TankMeasurement.Start(layout);
		for (int i = 0; i < tanks.Length; i++)
			if (!tanks[i].Combat.StartPatrol(Route(i))) throw new Exception($"Patrol {i}");
	}

	private Transform[] Route(int i)
	{
		if (!layout.Surround || i < layout.Near) return new[] { points[i] };

		int start = layout.RingIndex(i);
		var route = new Transform[layout.RingSteps];
		for (int step = 0; step < route.Length; step++)
			route[step] = rings[(start + 4 * (step + 1)) % rings.Length];
		return route;
	}

	private void MoveTarget(TankDirector sender)
	{
		if (sender != director) return;
		int tick = (runner.Tick.Raw - startTick) % 80;
		if (tick != 48 && tick != 79) return;
		player.transform.position = tick == 48 ? center + new Vector3(-160, 0, 0) : Target;
		Physics.SyncTransforms();
	}

	private void OnCollect(TankDirector sender)
	{
		if (sender.IsFinal || phase != Phase.Measure) return;
		int window = sender.ReportCount;
		int tick = sender.LastReportTick - startTick;
		if (tick != window * 320 || Math.Abs(sender.LastReportAt - window * 5d) > .00001)
			error = $"Unexpected collection at tick {tick}";

		if (run > 0)
		{
			string key = $"{run}\t{window}";
			TankMeasurement.Write(metrics, key);
			Record(key, tick);
			Progress = $"{run} / {config.Repeats}회 · {window * 5} / {config.Seconds}초";
		}
		if (window * 5 < layout.Seconds) return;
		TankMeasurement.Stop();
		BeforeTick = null;
		phase = Phase.Finish;
	}

	// Copy the events now. EnemyReport reuses this buffer on the next collection.
	private void Record(string key, int tick)
	{
		int seen = 0, engaged = 0, patrol = 0, moving = 0, shooters = 0, fired = 0;
		int received = 0, observed = 0, errors = 0;
		int participating = 0, recent = 0;
		for (int i = 0; i < tanks.Length; i++)
		{
			if (!director.TryGetSnapshot(i, out var snap) || snap.Slot != i || snap.Id != tanks[i].Object.Id)
				throw new Exception($"Missing or incorrect slot {i}");

			var ai = tanks[i];
			if (ai.Sensor.IsVisible) seen++;
			if (ai.Combat.State is State.StopAndFire or State.Approach or State.Reposition) engaged++;
			if (ai.Combat.State == State.Patrol) patrol++;
			if (snap.IsEngaged) participating++;
			int lastShot = snap.Shots == 0 ? -1 : snap.LastShotTick - startTick;
			if (snap.IsEngaged && lastShot >= 0 && tick - lastShot <= 3 * 64) recent++;
			bool moves = ai.MoveStatus == TankAI.MoveState.Moving;
			if (moves) moving++;
			Vector3 pos = ai.transform.position;
			Vector3 start = origins[i];
			float moved = Vector3.Distance(pos, start);
			string slot = $"{key}\t{i}";
			int scans = observers[i]?.Scans ?? -1;
			var cost = ai.Sensor.ScanCost;
			ai.Sensor.ScanCost = default;
			slots.Append(FormattableString.Invariant(
				$"{slot}\t{i < config.Near}\t{start.x:F3}\t{start.z:F3}\t{pos.x:F3}\t{pos.z:F3}\t{moved:F3}"));
			slots.Append(FormattableString.Invariant(
				$"\t{snap.CombatState}\t{snap.Sight}\t{moves}\t{scans}\t{snap.Shots}\t{snap.LastScanAt:F6}\t{snap.LastSeenAt:F6}"));
			if (config.Sensor)
				slots.Append($"\t{cost.Count}\t{cost.Ticks}\t{cost.Peak}");
			else
				slots.Append("\t-1\t-1\t-1");
			slots.Append($"\t{ai.Sensor.WaitSkips}\t{ai.Sensor.DistantSkips}");
			int capacity = ((List<EnemyEvent>)snap.Events).Capacity;
			slots.AppendLine($"\t{snap.IsEngaged}\t{lastShot}\t{snap.FireState}\t{capacity}\t{snap.EngagementTargetId}");
			ai.Sensor.WaitSkips = ai.Sensor.DistantSkips = 0;

			if (config.Verify)
			{
				observed += observers[i].Count;
				errors += observers[i].Verify(snap, source, slot, startTick);
			}
			int previous = fired;
			received += snap.Events.Count;
			for (int j = 0; j < snap.Events.Count; j++)
			{
				var ev = snap.Events[j];
				if (ev.Kind == EnemyEventKind.Fired) fired++;
				events.AppendLine($"{slot}\t{j}\t{ev.Tick - startTick}\t{ev.Kind}\t{ev.CombatState}\t{ev.Sight}\t{ev.ShotId}\t{ev.TargetId}");
			}
			if (fired > previous) shooters++;
		}

		periods.AppendLine(FormattableString.Invariant(
			$"{key}\t{tick}\t{director.LastReportAt:F6}\t{seen}\t{engaged}\t{patrol}\t{moving}\t{shooters}\t{fired}\t{received}\t{(config.Verify ? observed : -1)}\t{(config.Verify ? errors : -1)}\t{participating}\t{recent}"));
	}

	private void Save()
	{
		void Write(string name, StringBuilder rows) => File.WriteAllText(Path.Combine(folder, name + ".tsv"), rows.ToString());
		Write("periods", periods);
		Write("metrics", metrics);
		Write("slots", slots);
		Write("events", events);
		if (config.Verify) Write("source", source);
	}

	public void Dispose()
	{
		Application.logMessageReceived -= OnLog;
		Debug.unityLogger.filterLogType = logLevel;
		TankMeasurement.Stop();
		BeforeTick = null;
		if (director) director.Collected -= OnCollect;
		if (nav.valid) nav.Remove();
	}
}
#endif
