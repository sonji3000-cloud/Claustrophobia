using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(Rigidbody), typeof(TankHealth), typeof(MissionRunner))]
public sealed class CarentanMission : MonoBehaviour
{
	public enum Phase { Preparing, EnterTown, DestroyTarget, ReturnSouth, Succeeded, Failed }

	[Flags]
	internal enum Objective : uint { Entry = 1, Target = 2, Return = 4 }

	[SerializeField] private MissionRunner runner;

	private Rigidbody body;
	private TankHealth tiger;
#if UNITY_EDITOR
	private bool entrySkipped;

	internal bool EntrySkipped => IsSpawned && entrySkipped;
#endif

	internal MissionRunner Runner => runner;
	public bool IsSpawned => runner != null && runner.IsSpawned;
	public Phase CurrentPhase => GetPhase(IsSpawned ? runner.Progress : default);

	private void Awake()
	{
		body = GetComponent<Rigidbody>();
		tiger = GetComponent<TankHealth>();
		if (runner == null) runner = GetComponent<MissionRunner>();
	}

	internal void Begin(BoxCollider entry, BoxCollider exit, TankHealth target)
	{
		if (!IsSpawned || !runner.HasStateAuthority || CurrentPhase != Phase.Preparing) return;

		var fail = new DestroyTargetMission { Outcome = MissionStatus.Failed };
		fail.SetTarget(tiger);

		var enter = new EnterAreaMission
		{
			Objective = (uint)Objective.Entry,
			NextStep = (int)Phase.DestroyTarget
		};
		enter.SetPlayerTank(body);
		enter.SetTarget(entry);

		var destroy = new DestroyTargetMission
		{
			Objective = (uint)Objective.Target,
			NextStep = (int)Phase.ReturnSouth
		};
		destroy.SetTarget(target);

		var retreat = new ReturnAreaMission
		{
			Objective = (uint)Objective.Return,
			Outcome = MissionStatus.Succeeded
		};
		retreat.SetPlayerTank(body);
		retreat.SetTarget(exit);

		// The first matching condition wins, including an early target loss before entry.
		var stages = new Dictionary<int, Mission[]>(3)
		{
			[(int)Phase.EnterTown] = new Mission[] { fail, destroy, enter },
			[(int)Phase.DestroyTarget] = new Mission[] { fail, destroy },
			[(int)Phase.ReturnSouth] = new Mission[] { fail, retreat }
		};
		if (!runner.Begin((int)Phase.EnterTown, stages)) return;
#if UNITY_EDITOR
		entrySkipped = false;
#endif
	}

#if UNITY_EDITOR
	internal void SkipEntryForShot()
	{
		if (!IsSpawned || !runner.HasStateAuthority) return;

		MissionProgress progress = runner.Progress;
		bool skip = CurrentPhase == Phase.EnterTown;
		if (skip) progress.Step = (int)Phase.DestroyTarget;

		// Re-enter the active zone after a trial teleport to discard the previous position.
		if (runner.SetTrialProgress(progress) && skip) entrySkipped = true;
	}
#endif

	internal static Phase GetPhase(in MissionProgress progress) => progress.Status switch
	{
		MissionStatus.Active => (Phase)progress.Step,
		MissionStatus.Succeeded => Phase.Succeeded,
		MissionStatus.Failed => Phase.Failed,
		_ => Phase.Preparing
	};

	internal static string DescribeChange(MissionProgress previous, MissionProgress current)
	{
		var added = (Objective)(current.Completed & ~previous.Completed);
		string message = (added & Objective.Entry) != 0 ? "시가지 진입 완료" : null;

		if ((added & Objective.Target) != 0)
		{
			string target = GetPhase(current) == Phase.ReturnSouth
				? "지휘관 전차 격파 · 진입 통로로 복귀" : "지휘관 전차 격파";
			message = message == null ? target : message + "\n" + target;
		}

		string result = previous.Status == current.Status ? null : current.Status switch
		{
			MissionStatus.Succeeded => "복귀 완료 · 임무 성공",
			MissionStatus.Failed => "임무 실패 · 아군 전차 파괴",
			_ => null
		};
		return result == null ? message : message == null ? result : message + "\n" + result;
	}
}
