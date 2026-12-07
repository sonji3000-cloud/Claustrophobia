using System;
using Fusion;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(NetworkObject))]
public sealed class MissionRunner : NetworkBehaviour, IAfterTick
{
	[Networked, OnChangedRender(nameof(OnProgressChanged))]
	private MissionProgress NetworkProgress { get; set; }

	private MissionRule rule;
	private int[] conditions = Array.Empty<int>();

	public bool IsSpawned { get; private set; }
	public MissionProgress Progress => IsSpawned ? NetworkProgress : default;
	public event Action<MissionProgress> ProgressChanged;

	private bool CanWrite => IsSpawned && HasStateAuthority && Runner.IsServer;

	public override void Spawned()
	{
		IsSpawned = true;
		ProgressChanged?.Invoke(NetworkProgress);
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
		Apply(rule.Begin());
		return true;
	}

	void IAfterTick.AfterTick()
	{
		if (!CanWrite || !Runner.IsForward || conditions.Length == 0) return;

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

	private void OnProgressChanged() => ProgressChanged?.Invoke(NetworkProgress);

#if UNITY_EDITOR
	internal bool SetTrialProgress(MissionRule source, MissionProgress progress)
	{
		if (!CanWrite || rule != source || NetworkProgress.Status != MissionStatus.Active) return false;

		Apply(progress);
		return true;
	}
#endif
}
