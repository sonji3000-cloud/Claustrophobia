using System;
using Fusion;
using UnityEngine;

/// <summary>Host-side roster and periodic reports. Slot indices stay stable when a tank leaves.</summary>
[DisallowMultipleComponent]
public sealed class TankDirector : SimulationBehaviour, IBeforeTick
{
	[SerializeField, Min(0.1f)] private float reportInterval = 5f;

	private double startedAt;
	private EnemyReport[] reports = Array.Empty<EnemyReport>();
	private EnemySnapshot[] snapshots = Array.Empty<EnemySnapshot>();
	private PlayerCombatReport playerReport;
	private PlayerCombatSnapshot playerSnapshot;

	internal event Action Enabled;
	internal EngagementTracker Tracker { get; private set; }
	public event Action<TankDirector> Collected;

	// Live view through the last completed tick, independent of the periodic snapshots below.
	public TeamEngagement Engagement => Tracker?.Team ?? default;

	public bool TryGetEngagement(int slot, out EngagementState state)
	{
		state = default;
		return Tracker != null && Tracker.TryGet(slot, out state);
	}

	public bool TryGetRecentChange(int index, out EngagementChange change)
	{
		change = default;
		return Tracker != null && Tracker.TryGetRecent(index, out change);
	}

	public TankHealth Player { get; private set; }
	public int SlotCount => snapshots.Length;
	public int Count { get; private set; }
	public bool IsActive => RunId != Guid.Empty && Runner != null && Runner.IsRunning && Runner.IsServer;
	public Guid RunId { get; private set; }
	public int Tick => IsActive ? Runner.Tick.Raw : LastReportTick;
	public double Elapsed => IsActive ? Runner.SimulationTime - startedAt : LastReportAt;

	public int ReportCount { get; private set; }
	public double LastReportAt { get; private set; }
	public int LastReportTick { get; private set; }
	public double NextReportAt { get; private set; }
	public bool IsFinal { get; private set; }

	public bool IsRegistered(int slot) => (uint)slot < reports.Length && reports[slot] is { Removed: false };

	public bool TryGetSnapshot(int slot, out EnemySnapshot snapshot)
	{
		snapshot = (uint)slot < snapshots.Length ? snapshots[slot] : default;
		return snapshot.Events != null;
	}

	public bool TryGetPlayerSnapshot(out PlayerCombatSnapshot snapshot)
	{
		snapshot = playerSnapshot;
		return snapshot.Events != null;
	}

	internal void Bind(NetworkRunner host, Guid id, double start, TankHealth player, TankAI[] tanks)
	{
		if (!isActiveAndEnabled || host == null || !host.IsRunning || !host.IsServer) return;
		if (Runner == host && RunId == id) return;

		Unbind();

		host.AddGlobal(this);
		RunId = id;
		startedAt = start;
		Player = player;
		ReportCount = LastReportTick = 0;
		LastReportAt = 0d;
		IsFinal = false;
		NextReportAt = (Math.Floor(Elapsed / reportInterval) + 1d) * reportInterval;
		reports = new EnemyReport[tanks.Length];
		snapshots = new EnemySnapshot[tanks.Length];
		playerSnapshot = default;

		// The experiment target has health only. A real crew may also have a gun and marker.
		bool validPlayer = player != null && player.Object != null && player.Object.IsValid;
		Tracker = new EngagementTracker(tanks.Length, validPlayer ? player.Object.Id : default);
		if (validPlayer)
		{
			player.TryGetComponent(out TankGun gun);
			player.TryGetComponent(out TankPingSync ping);
			if (gun != null || ping != null)
				playerReport = new PlayerCombatReport(this, gun, ping, tanks.Length);
		}

		for (int i = 0; i < tanks.Length; i++)
			Register(i, tanks[i]);
	}

	// Read only completed ticks, including shots committed in TankGun.AfterTick.
	// The boundary tick itself belongs to the next interval.
	void IBeforeTick.BeforeTick()
	{
#if UNITY_EDITOR
		TankExperiment.BeforeTick?.Invoke(this);
#endif
		if (!IsActive) return;
		Tracker.Advance(Tick, Elapsed);
		if (Elapsed < NextReportAt) return;

		NextReportAt += reportInterval;
		Collect(false);
	}

	private void Collect(bool final)
	{
#if UNITY_EDITOR
		var sample = new TankMeasurement.Scope(TankMeasurement.Op.Collect);
#endif
		LastReportAt = Elapsed;
		LastReportTick = Tick;
		IsFinal = final;
		if (!final) ReportCount++;
		if (playerReport != null) playerSnapshot = playerReport.Collect();

		for (int i = 0; i < reports.Length; i++)
		{
			EnemyReport report = reports[i];
			snapshots[i] = report != null ? report.Collect() : default;
			if (report != null && report.Removed) reports[i] = null;
		}

#if UNITY_EDITOR
		sample.Dispose();
#endif
		Collected?.Invoke(this);
	}

	private void Register(int slot, TankAI ai)
	{
		// Unselected slots, despawned tanks and wrecks stay empty on rebind.
		if (ai == null || ai.Object == null || !ai.Object.IsValid) return;

		if (!ai.IsHost || ai.Runner != Runner || ai.Sensor == null || ai.Gun == null
			|| ai.Health == null || (!ai.IsStationary && ai.Combat == null))
		{
			Debug.LogWarning($"[Director] 전차 슬롯 {slot}의 권한 또는 구성 요소를 확인하세요.", ai);
			return;
		}

		if (ai.Health.Destroyed) return;
		for (int i = 0; i < slot; i++)
			if (reports[i]?.AI == ai) return;

		// Construction can emit an initial Engaged event for a mid-round binding.
		Tracker.Register(slot, ai.Object.Id, ai.name, playerReport != null && playerReport.MarkedTarget == ai.Object.Id);
		reports[slot] = new EnemyReport(this, slot, ai);
		playerReport?.Register(ai);
		ai.Removed += OnRemoved;
		Count++;
	}

	private void OnRemoved(TankAI ai)
	{
#if UNITY_EDITOR
		using var sample = new TankMeasurement.Scope(TankMeasurement.Op.Removed);
#endif
		for (int i = 0; i < reports.Length; i++)
		{
			if (reports[i]?.AI != ai) continue;

			ai.Removed -= OnRemoved;
			reports[i].Remove();
			Count--;
			return;
		}
	}

	internal void Unbind()
	{
		if (RunId == Guid.Empty) return;

		// Preserve the last partial interval for inspection until the next deployment.
		Tracker.Advance(Tick, Elapsed, true);
		if (Elapsed > LastReportAt || HasPending()) Collect(true);

		playerReport?.Unbind();
		playerReport = null;

		for (int i = 0; i < reports.Length; i++)
		{
			EnemyReport report = reports[i];
			if (report == null || report.Removed) continue;

			report.Unbind();
			if (report.AI != null) report.AI.Removed -= OnRemoved;
		}

		reports = Array.Empty<EnemyReport>();
		Count = 0;
		Player = null;
		RunId = Guid.Empty;
		if (Runner != null && Runner.IsRunning) Runner.RemoveGlobal(this);
	}

	private bool HasPending()
	{
		if (playerReport?.HasPending == true) return true;
		for (int i = 0; i < reports.Length; i++)
			if (reports[i]?.HasPending == true) return true;

		return false;
	}

	private void OnValidate()
	{
		reportInterval = float.IsFinite(reportInterval) ? Mathf.Max(0.1f, reportInterval) : 5f;
	}

	private void OnEnable() => Enabled?.Invoke();
	private void OnDisable() => Unbind();
}
