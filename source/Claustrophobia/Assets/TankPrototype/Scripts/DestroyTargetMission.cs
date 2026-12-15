internal sealed class DestroyTargetMission : Mission<TankHealth>
{
	internal override bool IsCompleted() => Target != null && Target.IsReady && Target.Destroyed;
}
