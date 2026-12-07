using System;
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
	private CarentanMissionRule rule;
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

		var mapRule = new CarentanMissionRule(body, tiger, target, entry, exit);
		if (!runner.Begin(mapRule)) return;
#if UNITY_EDITOR
		rule = mapRule;
		entrySkipped = false;
#endif
	}

#if UNITY_EDITOR
	internal void SkipEntryForShot()
	{
		if (!IsSpawned || !runner.HasStateAuthority || rule == null) return;

		rule.ResetRoute();
		if (CurrentPhase != Phase.EnterTown) return;

		entrySkipped = runner.SetTrialProgress(rule,
			new MissionProgress(MissionStatus.Active, (int)Phase.DestroyTarget, runner.Progress.Completed));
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
