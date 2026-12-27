using System;
using Fusion;
using UnityEngine;

/// <summary>Host-side roster for a deployment. Slot indices stay stable when a tank leaves.</summary>
[DisallowMultipleComponent]
public sealed class TankDirector : MonoBehaviour
{
	private NetworkRunner runner;
	private double startedAt;
	private EnemyReport[] reports = Array.Empty<EnemyReport>();

	internal event Action Enabled;

	public TankHealth Player { get; private set; }
	public int SlotCount => reports.Length;
	public int Count { get; private set; }
	public bool IsActive => runner != null && runner.IsRunning && runner.IsServer;

	public Guid RunId { get; private set; }
	public int Tick => IsActive ? runner.Tick.Raw : 0;
	public double Elapsed => IsActive ? runner.SimulationTime - startedAt : 0d;

	public EnemyReport GetReport(int slot) => (uint)slot < reports.Length ? reports[slot] : null;

	internal void Bind(NetworkRunner host, Guid id, double start, TankHealth player, TankAI[] tanks)
	{
		if (!isActiveAndEnabled || host == null || !host.IsRunning || !host.IsServer) return;
		if (runner == host && RunId == id) return;

		Unbind();

		runner = host;
		RunId = id;
		startedAt = start;
		Player = player;
		reports = new EnemyReport[tanks.Length];

		for (int i = 0; i < tanks.Length; i++)
			Register(i, tanks[i]);
	}

	private void Register(int slot, TankAI ai)
	{
		// Unselected slots, despawned tanks and wrecks stay empty on rebind.
		if (ai == null || ai.Object == null || !ai.Object.IsValid) return;

		if (!ai.IsHost || ai.Runner != runner || ai.Sensor == null || ai.Gun == null
			|| ai.Health == null || (!ai.IsStationary && ai.Combat == null))
		{
			Debug.LogWarning($"[Director] 전차 슬롯 {slot}의 권한 또는 구성 요소를 확인하세요.", ai);
			return;
		}

		if (ai.Health.Destroyed) return;
		for (int i = 0; i < slot; i++)
			if (reports[i]?.AI == ai) return;

		reports[slot] = new EnemyReport(this, slot, ai);
		ai.Removed += OnRemoved;
		Count++;
	}

	private void OnRemoved(TankAI ai)
	{
		for (int i = 0; i < reports.Length; i++)
		{
			if (reports[i]?.AI != ai) continue;

			Remove(i);
			return;
		}
	}

	private void Remove(int slot)
	{
		EnemyReport report = reports[slot];
		if (report == null) return;

		report.Unbind();
		if (report.AI != null) report.AI.Removed -= OnRemoved;
		reports[slot] = null;
		Count--;
	}

	internal void Unbind()
	{
		for (int i = 0; i < reports.Length; i++)
			Remove(i);

		reports = Array.Empty<EnemyReport>();
		Player = null;
		runner = null;
		RunId = Guid.Empty;
		startedAt = 0d;
	}

	private void OnEnable() => Enabled?.Invoke();
	private void OnDisable() => Unbind();
}
