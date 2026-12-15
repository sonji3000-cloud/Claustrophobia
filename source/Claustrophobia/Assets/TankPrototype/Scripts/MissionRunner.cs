using System;
using System.Collections.Generic;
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
	private Dictionary<int, Mission[]> stages;
	private Mission[] active = Array.Empty<Mission>();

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
		stages = null;
		active = Array.Empty<Mission>();
	}

	internal bool Begin(int firstStep, Dictionary<int, Mission[]> missions)
	{
		if (!CanWrite || NetworkProgress.Status != MissionStatus.Preparing) return false;

		stages = missions;
		startedAt = Runner.SimulationTime;
		Apply(new MissionProgress(MissionStatus.Active, firstStep));
		return true;
	}

	internal void RecordKill()
	{
		if (CanWrite && NetworkProgress.Status == MissionStatus.Active) DestroyedTanks++;
	}

	void IAfterTick.AfterTick()
	{
		if (!CanWrite || !Runner.IsForward || active.Length == 0) return;

		// Only the host advances the clock, even while clients wait for a timeout.
		int seconds = (int)(Runner.SimulationTime - startedAt);
		if (PlaySeconds != seconds) PlaySeconds = seconds;

		MissionProgress current = NetworkProgress;
		foreach (Mission mission in active)
		{
			if (!mission.IsCompleted()) continue;

			MissionStatus status = mission.Outcome;
			int step = status == MissionStatus.Active ? mission.NextStep : current.Step;
			Apply(new MissionProgress(status, step, current.Completed | mission.Objective));
			break;
		}
	}

	private void Apply(MissionProgress progress)
	{
		active = progress.Status == MissionStatus.Active ? stages[progress.Step] : Array.Empty<Mission>();
		foreach (Mission mission in active) mission.OnEnter();

		NetworkProgress = progress;
	}

	private void CacheRecord() => GameRecord.Current.Capture(PlaySeconds, NetworkProgress, DestroyedTanks);

	private void OnProgressChanged()
	{
		CacheRecord();
		ProgressChanged?.Invoke(NetworkProgress);
	}

#if UNITY_EDITOR
	internal bool SetTrialProgress(MissionProgress progress)
	{
		if (!CanWrite || NetworkProgress.Status != MissionStatus.Active) return false;

		Apply(progress);
		return true;
	}
#endif
}
