using Fusion;

/// <summary>One live enemy in a stable deployment slot.</summary>
public sealed class EnemyReport
{
	public int Slot { get; }
	public NetworkId Id { get; }
	public bool IsStationary => AI.IsStationary;

	public TankAI AI { get; }
	public TankSensor Sensor => AI.Sensor;
	public TankCombat Combat => AI.Combat;
	public TankGun Gun => AI.Gun;
	public TankHealth Health => AI.Health;

	internal EnemyReport(int slot, TankAI ai)
	{
		Slot = slot;
		Id = ai.Object.Id;
		AI = ai;
	}
}
