using UnityEngine;

internal sealed class ReturnAreaMission : AreaMission
{
	private bool enteredExit;

	internal override void OnEnter()
	{
		base.OnEnter();
		enteredExit = false;
	}

	protected override bool Crossed(Vector3 start, Vector3 end, Vector3 size)
	{
		Vector3 half = size * .5f;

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
