using System;
using UnityEngine;
using Objective = CarentanMission.Objective;
using Phase = CarentanMission.Phase;

internal sealed class CarentanMissionRule : MissionRule
{
	private const int TigerDestroyed = 0;
	private const int TargetDestroyed = 1;
	private const int EntryCrossed = 2;
	private const int ExitCrossed = 3;

	private static readonly int[] enter = { TigerDestroyed, TargetDestroyed, EntryCrossed };
	private static readonly int[] destroy = { TigerDestroyed, TargetDestroyed };
	private static readonly int[] retreat = { TigerDestroyed, ExitCrossed };

	private readonly Rigidbody body;
	private readonly TankHealth tiger;
	private readonly TankHealth target;
	private readonly BoxCollider entry;
	private readonly BoxCollider exit;
	private Vector3 previous;
	private Vector3 current;
	private bool enteredExit;

	internal CarentanMissionRule(Rigidbody body, TankHealth tiger, TankHealth target, BoxCollider entry, BoxCollider exit)
	{
		this.body = body;
		this.tiger = tiger;
		this.target = target;
		this.entry = entry;
		this.exit = exit;
	}

	internal override MissionProgress Begin()
	{
		ResetRoute();
		return new MissionProgress(MissionStatus.Active, (int)Phase.EnterTown);
	}

	internal override int[] GetConditions(int step) => (Phase)step switch
	{
		Phase.EnterTown => enter,
		Phase.DestroyTarget => destroy,
		Phase.ReturnSouth => retreat,
		_ => Array.Empty<int>()
	};

	internal override void Sample()
	{
		previous = current;
		current = body.worldCenterOfMass;
	}

	internal override MissionProgress Check(int condition, in MissionProgress progress) => condition switch
	{
		TigerDestroyed when tiger.Destroyed =>
			new MissionProgress(MissionStatus.Failed, progress.Step, progress.Completed),
		TargetDestroyed when target != null && target.IsReady && target.Destroyed =>
			Advance(progress, Phase.ReturnSouth, Objective.Target),
		EntryCrossed when CrossedEntry(previous, current) =>
			Advance(progress, Phase.DestroyTarget, Objective.Entry),
		ExitCrossed when CrossedExit(previous, current) =>
			new MissionProgress(MissionStatus.Succeeded, progress.Step, progress.Completed | (uint)Objective.Return),
		_ => progress
	};

	private static MissionProgress Advance(in MissionProgress progress, Phase phase, Objective objective) =>
		new MissionProgress(MissionStatus.Active, (int)phase, progress.Completed | (uint)objective);

	internal void ResetRoute()
	{
		previous = current = body.worldCenterOfMass;
		enteredExit = false;
	}

	private bool CrossedEntry(Vector3 from, Vector3 to)
	{
		var bounds = new Bounds(entry.center, entry.size);
		Vector3 start = entry.transform.InverseTransformPoint(from);
		Vector3 end = entry.transform.InverseTransformPoint(to);
		if (bounds.Contains(start)) return false;
		if (bounds.Contains(end)) return true;

		Vector3 travel = end - start;
		float length = travel.magnitude;
		return length > 0f && bounds.IntersectRay(new Ray(start, travel / length), out float distance)
			&& distance <= length;
	}

	private bool CrossedExit(Vector3 from, Vector3 to)
	{
		Vector3 start = exit.transform.InverseTransformPoint(from) - exit.center;
		Vector3 end = exit.transform.InverseTransformPoint(to) - exit.center;
		Vector3 half = exit.size * .5f;

		// The trigger's local +Z face is the town side, and its -Z face is the way out.
		if (!enteredExit && start.z > half.z && end.z <= half.z)
			enteredExit = IsAcrossFace(AtDepth(start, end, half.z), half);

		if (!enteredExit) return false;
		if (end.z < -half.z)
		{
			enteredExit = false;
			return start.z >= -half.z && IsAcrossFace(AtDepth(start, end, -half.z), half);
		}

		if (end.z > half.z || !IsAcrossFace(end, half)) enteredExit = false;
		return false;
	}

	private static Vector3 AtDepth(Vector3 from, Vector3 to, float depth) =>
		Vector3.LerpUnclamped(from, to, (depth - from.z) / (to.z - from.z));

	private static bool IsAcrossFace(Vector3 point, Vector3 half) =>
		Mathf.Abs(point.x) <= half.x && Mathf.Abs(point.y) <= half.y;
}
