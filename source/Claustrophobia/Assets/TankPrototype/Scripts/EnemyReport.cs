using Fusion;
using UnityEngine;
using FireCheck = TankAI.FireCheck;

/// <summary>One live enemy in a stable deployment slot.</summary>
public sealed class EnemyReport
{
	private readonly TankDirector director;
	private TankTarget combatTarget;
	private uint targetVersion;
	private TankHealth fireTarget;
	private FireCheck fireState;

	public int Slot { get; }
	public NetworkId Id { get; }
	public bool IsStationary => AI.IsStationary;

	public TankAI AI { get; }
	public TankSensor Sensor => AI.Sensor;
	public TankCombat Combat => AI.Combat;
	public TankGun Gun => AI.Gun;
	public TankHealth Health => AI.Health;

	public TankSensor.SightState Sight { get; private set; }
	public Collider Blocker { get; private set; }
	public bool IsVisible => Sight == TankSensor.SightState.Visible;
	public bool HasSeen => Sightings > 0;
	public double LastScanAt { get; private set; } = -1d;

	public int Sightings { get; private set; }
	public int Losses => Sightings - (IsVisible ? 1 : 0);
	public double FirstSeenAt { get; private set; } = -1d;
	public double AcquiredAt { get; private set; } = -1d;
	public double LastSeenAt { get; private set; } = -1d;
	public Vector3 LastSeenPosition { get; private set; }
	public double LostAt { get; private set; } = -1d;
	public TankSensor.SightState LossReason { get; private set; }
	public Collider LossBlocker { get; private set; }

	// On a mid-round bind we only know how long we have observed the current state.
	public bool HasCombat => StateSince >= 0d;
	public TankCombat.CombatState CombatState { get; private set; }
	public TankCombat.CombatState PreviousState { get; private set; }
	public double StateSince { get; private set; } = -1d;
	public int StateTick { get; private set; }
	public int StateChanges { get; private set; }
	public string StateReason { get; private set; } = "";
	public TankTarget CombatTarget => combatTarget != null && combatTarget.Version == targetVersion
		&& combatTarget.CanTarget ? combatTarget : null;

	public TankGun.ChamberState Chamber { get; private set; }
	public TankHealth FireTarget => fireTarget != null && fireTarget.isActiveAndEnabled
		&& !fireTarget.Destroyed ? fireTarget : null;
	public FireCheck FireState => FireTarget != null ? fireState : FireCheck.Unknown;
	public bool CanFire => FireState == FireCheck.Ready;
	public string FireBlockReason { get; private set; } = "";

	// Keep the completed test visible even when the chamber changes in the same tick.
	public FireCheck LastCheck { get; private set; }
	public double LastCheckAt { get; private set; } = -1d;
	public int LastCheckTick { get; private set; }

	public int Shots { get; private set; }
	public int LastShotId { get; private set; }
	public int LastShotTick { get; private set; }
	public double FirstShotAt { get; private set; } = -1d;
	public double LastShotAt { get; private set; } = -1d;
	public TankHealth LastShotTarget { get; private set; }

	internal EnemyReport(TankDirector director, int slot, TankAI ai)
	{
		this.director = director;
		Slot = slot;
		Id = ai.Object.Id;
		AI = ai;

		Sensor.Scanned += OnScanned;
		Sensor.Cleared += OnCleared;

		Chamber = Gun.State;
		ReadFireState(ai);
		AI.FireChecked += OnFireChecked;
		Gun.StateChanged += OnChamberChanged;
		Gun.FireTraced += OnFireTraced;

		if (Combat != null)
		{
			RecordCombat(Combat);
			Combat.StateChanged += OnCombatChanged;
		}
	}

	internal void Unbind()
	{
		if (Sensor != null)
		{
			Sensor.Scanned -= OnScanned;
			Sensor.Cleared -= OnCleared;
		}

		if (Combat != null) Combat.StateChanged -= OnCombatChanged;
		AI.FireChecked -= OnFireChecked;
		if (Gun != null)
		{
			Gun.StateChanged -= OnChamberChanged;
			Gun.FireTraced -= OnFireTraced;
		}
	}

	private void ReadFireState(TankAI ai)
	{
		fireTarget = ai.HasLiveTarget ? ai.TargetHealth : null;
		fireState = ai.LastFireCheck;
		FireBlockReason = fireState is FireCheck.AimBlocked or FireCheck.GunBlocked
			or FireCheck.Obstructed or FireCheck.Miss ? ai.AttackBlockReason : "";
		if (fireState == FireCheck.Ready && Chamber != TankGun.ChamberState.Ready)
			fireState = FireCheck.Reloading;
	}

	private void OnFireChecked(TankAI ai)
	{
		ReadFireState(ai);
		if (fireState is not (FireCheck.Ready or FireCheck.RequestFailed or FireCheck.GunBlocked
			or FireCheck.Obstructed or FireCheck.Miss)) return;

		LastCheck = fireState;
		LastCheckAt = director.Elapsed;
		LastCheckTick = director.Tick;
	}

	private void OnChamberChanged(TankGun.ChamberState state)
	{
		Chamber = state;
		if (fireState == FireCheck.AimBlocked) return;

		FireBlockReason = "";
		fireState = state == TankGun.ChamberState.Ready ? FireCheck.Waiting : FireCheck.Reloading;
	}

	private void OnFireTraced(TankGun gun, TankGun.FireTrace trace, int request, string reason)
	{
		// AI requests are queued. Only Fired carries a committed ShotCount.
		if (trace != TankGun.FireTrace.Fired || gun.ShotCount == LastShotId) return;

		LastShotId = gun.ShotCount;
		LastShotAt = director.Elapsed;
		LastShotTick = director.Tick;
		LastShotTarget = AI.TargetHealth;
		if (Shots == 0) FirstShotAt = LastShotAt;
		Shots++;
	}

	private void OnCombatChanged(TankCombat combat, TankCombat.CombatState previous, string reason)
	{
		PreviousState = previous;
		StateReason = reason;
		StateChanges++;
		RecordCombat(combat);
	}

	private void RecordCombat(TankCombat combat)
	{
		CombatState = combat.State;
		StateSince = director.Elapsed;
		StateTick = director.Tick;

		// ClearState raises the Idle transition before clearing its old target.
		combatTarget = CombatState == TankCombat.CombatState.Idle ? null : combat.Target;
		targetVersion = combat.TargetVersion;
	}

	private void OnScanned(TankSensor sensor)
	{
		LastScanAt = director.Elapsed;
		ApplySight(sensor.ReadTarget(director.Player), LastScanAt);
	}

	private void OnCleared()
	{
		LastScanAt = -1d;
		ApplySight(default, director.Elapsed);
	}

	private void ApplySight(TankSensor.Reading reading, double now)
	{
		bool wasVisible = IsVisible;
		Sight = reading.State;
		Blocker = reading.Blocker;

		// A partial obstruction can change the blocker while the player remains visible.
		if (IsVisible)
		{
			if (!wasVisible)
			{
				if (!HasSeen) FirstSeenAt = now;
				AcquiredAt = now;
				Sightings++;
			}

			LastSeenPosition = reading.SeenPosition;
			LastSeenAt = now;
		}
		else if (wasVisible)
		{
			LostAt = now;
			LossReason = Sight;
			LossBlocker = Blocker;
		}
	}
}
