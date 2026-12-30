using System.Collections.Generic;
using Fusion;
using UnityEngine;
using FireCheck = TankAI.FireCheck;

/// <summary>Per-tank recorder. The director only receives a copy on collection.</summary>
internal sealed class EnemyReport
{
	private readonly TankDirector director;
	private EnemySnapshot state;
	private List<EnemyEvent> pending = new(32);
	private List<EnemyEvent> published = new(32);
	private TankTarget combatTarget;
	private uint targetVersion;
	private TankHealth fireTarget;
	private Collider blocker;

	internal TankAI AI { get; }
	internal bool Removed => state.Removed;
	internal bool HasPending => pending.Count != 0;
	private TankSensor Sensor => AI.Sensor;
	private TankCombat Combat => AI.Combat;
	private TankGun Gun => AI.Gun;

	internal EnemyReport(TankDirector director, int slot, TankAI ai)
	{
		this.director = director;
		AI = ai;
		state.Slot = slot;
		state.Id = ai.Object.Id;
		state.PlayerId = TargetId(director.Player);
		state.Name = ai.name;
		state.IsStationary = ai.IsStationary;
		state.LastScanAt = state.FirstSeenAt = state.AcquiredAt = state.LastSeenAt = state.LostAt = -1d;
		state.StateSince = state.LastCheckAt = state.FirstShotAt = state.LastShotAt = -1d;

		Sensor.Scanned += OnScanned;
		Sensor.Cleared += OnCleared;

		state.Chamber = Gun.State;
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
		if (Removed) return;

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

	internal void Remove()
	{
		Unbind();
		state.Removed = true;
		Record(EnemyEventKind.Removed);
	}

	private void Record(EnemyEventKind kind, string reason = null)
	{
		pending.Add(new EnemyEvent(kind, director.Tick, director.Elapsed, in state, reason));
	}

	internal EnemySnapshot Collect()
	{
		// Only the newly published list is exposed. The next interval writes to the other one.
		(published, pending) = (pending, published);
		pending.Clear();
		EnemySnapshot snapshot = state;
		snapshot.Events = published;

		if (Removed || combatTarget == null || combatTarget.Version != targetVersion || !combatTarget.CanTarget)
		{
			snapshot.CombatTarget = null;
			snapshot.CombatTargetId = default;
		}
		if (Removed || fireTarget == null || !fireTarget.isActiveAndEnabled || fireTarget.Destroyed)
		{
			snapshot.FireTarget = null;
			snapshot.FireTargetId = default;
			snapshot.FireState = FireCheck.Unknown;
		}

		snapshot.RemembersPlayer = !Removed && Sensor != null && Sensor.HasMemory
			&& Sensor.SelectedTarget != null && Sensor.SelectedTarget.Health == director.Player;
		return snapshot;
	}

	private static NetworkId TargetId(TankHealth health) =>
		health != null && health.Object != null && health.Object.IsValid ? health.Object.Id : default;

	private void ReadFireState(TankAI ai)
	{
		TankHealth target = ai.HasLiveTarget ? ai.TargetHealth : null;
		if (!ReferenceEquals(target, fireTarget))
		{
			fireTarget = target;
			state.FireTarget = target != null ? target.name : null;
			state.FireTargetId = TargetId(target);
		}

		state.FireState = ai.LastFireCheck;
		state.FireBlockReason = state.FireState is FireCheck.AimBlocked or FireCheck.GunBlocked
			or FireCheck.Obstructed or FireCheck.Miss ? ai.AttackBlockReason : "";
		if (state.FireState == FireCheck.Ready && state.Chamber != TankGun.ChamberState.Ready)
			state.FireState = FireCheck.Reloading;
	}

	private void OnFireChecked(TankAI ai)
	{
#if UNITY_EDITOR
		using var sample = new TankMeasurement.Scope(TankMeasurement.Op.FireChecked);
#endif
		ReadFireState(ai);
		Record(EnemyEventKind.FireCheck, state.FireBlockReason);
		if (state.FireState is not (FireCheck.Ready or FireCheck.RequestFailed or FireCheck.GunBlocked
			or FireCheck.Obstructed or FireCheck.Miss)) return;

		state.LastCheck = state.FireState;
		state.LastCheckAt = director.Elapsed;
		state.LastCheckTick = director.Tick;
	}

	private void OnChamberChanged(TankGun.ChamberState chamber)
	{
#if UNITY_EDITOR
		using var sample = new TankMeasurement.Scope(TankMeasurement.Op.ChamberChanged);
#endif
		state.Chamber = chamber;
		Record(EnemyEventKind.Chamber);
		if (state.FireState == FireCheck.AimBlocked) return;

		state.FireBlockReason = "";
		state.FireState = chamber == TankGun.ChamberState.Ready ? FireCheck.Waiting : FireCheck.Reloading;
	}

	private void OnFireTraced(TankGun gun, TankGun.FireTrace trace, int request, string reason)
	{
#if UNITY_EDITOR
		using var sample = new TankMeasurement.Scope(TankMeasurement.Op.FireTraced);
#endif
		if (trace != TankGun.FireTrace.Fired || gun.ShotCount == state.LastShotId) return;

		state.LastShotId = gun.ShotCount;
		state.LastShotAt = director.Elapsed;
		state.LastShotTick = director.Tick;
		TankHealth target = AI.TargetHealth;
		state.LastShotTarget = target == fireTarget ? state.FireTarget : target != null ? target.name : null;
		state.LastShotTargetId = TargetId(target);
		if (state.Shots == 0) state.FirstShotAt = state.LastShotAt;
		state.Shots++;
		Record(EnemyEventKind.Fired);
	}

	private void OnCombatChanged(TankCombat combat, TankCombat.CombatState previous, string reason)
	{
#if UNITY_EDITOR
		using var sample = new TankMeasurement.Scope(TankMeasurement.Op.CombatChanged);
#endif
		state.PreviousState = previous;
		state.StateReason = reason;
		state.StateChanges++;
		RecordCombat(combat);
		Record(EnemyEventKind.Combat, reason);
	}

	private void RecordCombat(TankCombat combat)
	{
		state.CombatState = combat.State;
		state.StateSince = director.Elapsed;
		state.StateTick = director.Tick;

		// ClearState raises Idle before clearing the target.
		TankTarget target = combat.State == TankCombat.CombatState.Idle ? null : combat.Target;
		if (ReferenceEquals(target, combatTarget) && targetVersion == combat.TargetVersion) return;

		combatTarget = target;
		targetVersion = combat.TargetVersion;
		state.CombatTarget = target != null ? target.name : null;
		state.CombatTargetId = target != null ? TargetId(target.Health) : default;
	}

	private void OnScanned(TankSensor sensor)
	{
#if UNITY_EDITOR
		using var sample = new TankMeasurement.Scope(TankMeasurement.Op.Scanned);
#endif
		state.LastScanAt = director.Elapsed;
		ApplySight(sensor.ReadTarget(director.Player), state.LastScanAt);
	}

	private void OnCleared()
	{
#if UNITY_EDITOR
		using var sample = new TankMeasurement.Scope(TankMeasurement.Op.Cleared);
#endif
		state.LastScanAt = -1d;
		ApplySight(default, director.Elapsed);
	}

	private void ApplySight(TankSensor.Reading reading, double now)
	{
		bool wasVisible = state.IsVisible;
		state.Sight = reading.State;
		if (!ReferenceEquals(blocker, reading.Blocker))
		{
			blocker = reading.Blocker;
			state.Blocker = blocker != null ? blocker.name : null;
		}

		if (state.IsVisible)
		{
			state.LastSeenPosition = reading.SeenPosition;
			state.LastSeenAt = now;
			if (wasVisible) return;

			if (!state.HasSeen) state.FirstSeenAt = now;
			state.AcquiredAt = now;
			state.Sightings++;
			Record(state.Sightings == 1 ? EnemyEventKind.Found : EnemyEventKind.Reacquired);
		}
		else if (wasVisible)
		{
			state.LostAt = now;
			state.LossReason = state.Sight;
			state.LossBlocker = state.Blocker;
			Record(EnemyEventKind.Lost, state.LossBlocker);
		}
	}
}
