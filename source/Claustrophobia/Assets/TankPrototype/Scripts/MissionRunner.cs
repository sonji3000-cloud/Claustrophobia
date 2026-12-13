using System;
using Fusion;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject))]
public sealed class MissionRunner : NetworkBehaviour, IAfterTick
{
	[Networked, OnChangedRender(nameof(OnProgressChanged))]
	private MissionProgress NetworkProgress { get; set; }

	[Networked, OnChangedRender(nameof(CacheRecord))]
	private int PlaySeconds { get; set; }

	[Networked, OnChangedRender(nameof(CacheRecord))]
	private int DestroyedTanks { get; set; }

	private double startedAt;
	private MissionRule rule;
	private int[] conditions = Array.Empty<int>();

	public bool IsSpawned { get; private set; }
	public MissionProgress Progress => IsSpawned ? NetworkProgress : default;
	public event Action<MissionProgress> ProgressChanged;

	private bool CanWrite => IsSpawned && HasStateAuthority && Runner.IsServer;

	public override void Spawned()
	{
		IsSpawned = true;
		OnProgressChanged();
	}

	public override void Despawned(NetworkRunner runner, bool hasState)
	{
		IsSpawned = false;
		rule = null;
		conditions = Array.Empty<int>();
	}

	internal bool Begin(MissionRule next)
	{
		if (!CanWrite || NetworkProgress.Status != MissionStatus.Preparing) return false;

		rule = next;
		startedAt = Runner.SimulationTime;
		Apply(rule.Begin());
		return true;
	}

	internal void RecordKill()
	{
		if (CanWrite && NetworkProgress.Status == MissionStatus.Active) DestroyedTanks++;
	}

	void IAfterTick.AfterTick()
	{
		if (!CanWrite || !Runner.IsForward || conditions.Length == 0) return;

		// Only the host advances the clock, even while clients wait for a timeout.
		int seconds = (int)(Runner.SimulationTime - startedAt);
		if (PlaySeconds != seconds) PlaySeconds = seconds;

		MissionProgress current = NetworkProgress;
		rule.Sample();

		foreach (int condition in conditions)
		{
			MissionProgress next = rule.Check(condition, current);
			if (next.Status == current.Status && next.Step == current.Step
				&& next.Completed == current.Completed) continue;

			Apply(next);
			break;
		}
	}

	private void Apply(MissionProgress progress)
	{
		conditions = progress.Status == MissionStatus.Active
			? rule.GetConditions(progress.Step) : Array.Empty<int>();
		NetworkProgress = progress;
	}

	private void CacheRecord() => GameRecord.Current.Capture(PlaySeconds, NetworkProgress, DestroyedTanks);

	private void OnProgressChanged()
	{
		CacheRecord();
		ProgressChanged?.Invoke(NetworkProgress);
	}

#if UNITY_EDITOR
	internal bool SetTrialProgress(MissionRule source, MissionProgress progress)
	{
		if (!CanWrite || rule != source || NetworkProgress.Status != MissionStatus.Active) return false;

		Apply(progress);
		return true;
	}
#endif
}
