using Fusion;

public enum MissionStatus
{
	Preparing,
	Active,
	Succeeded,
	Failed
}

public struct MissionProgress : INetworkStruct
{
	public MissionStatus Status;
	public int Step;
	public uint Completed;

	public MissionProgress(MissionStatus status, int step, uint completed = 0)
	{
		Status = status;
		Step = step;
		Completed = completed;
	}
}
