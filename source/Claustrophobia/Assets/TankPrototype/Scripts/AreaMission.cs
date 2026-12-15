using UnityEngine;

internal abstract class AreaMission : Mission<BoxCollider>
{
	private Vector3 previous;

	internal override void OnEnter() => previous = PlayerTank.worldCenterOfMass;

	internal sealed override bool IsCompleted()
	{
		if (PlayerTank == null || Target == null || !Target.enabled || !Target.gameObject.activeInHierarchy)
			return false;

		Vector3 current = PlayerTank.worldCenterOfMass;
		Transform zone = Target.transform;
		Vector3 start = zone.InverseTransformPoint(previous) - Target.center;
		Vector3 end = zone.InverseTransformPoint(current) - Target.center;
		previous = current;

		return Crossed(start, end, Target.size);
	}

	protected abstract bool Crossed(Vector3 start, Vector3 end, Vector3 size);
}
