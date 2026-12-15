using UnityEngine;

internal abstract class Mission
{
	internal uint Objective { get; set; }
	internal int NextStep { get; set; }
	internal MissionStatus Outcome { get; set; } = MissionStatus.Active;

	protected Rigidbody PlayerTank { get; private set; }

	internal void SetPlayerTank(Rigidbody playerTank) => PlayerTank = playerTank;

	internal virtual void OnEnter() { }
	internal abstract bool IsCompleted();
}

internal abstract class Mission<TTarget> : Mission where TTarget : Component
{
	protected TTarget Target { get; private set; }

	internal void SetTarget(TTarget target) => Target = target;
}
