using System.Collections.Generic;
using Fusion;
using UnityEngine;
using FireCheck = TankAI.FireCheck;
using State = TankCombat.CombatState;

/// <summary>Per-tank recorder. The tracker consumes changes separately from periodic snapshots.</summary>
internal sealed class EnemyReport
{
	private readonly TankDirector director;
	private EnemySnapshot state;
	private List<EnemyEvent> pending = new(16);
	private List<EnemyEvent> published = new(16);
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

		ReadFireState(ai);
		AI.FireChecked += OnFireChecked;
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
		if (Gun != null) Gun.FireTraced -= OnFireTraced;
	}

	internal void Remove()
	{
		Unbind();
		EngagementEnd end = ExitReason(EngagementEnd.Removed);
		SetEngagement(false, default, "Removed", end);
		state.Removed = true;
		Record(EnemyEventKind.Removed, end: end);
	}

	private void Record(EnemyEventKind kind, string reason = null, EngagementEnd end = EngagementEnd.None)
	{
		var item = new EnemyEvent(kind, director.Tick, director.Elapsed, in state, reason, end);
		pending.Add(item);
		director.Tracker.Record(state.Slot, in item);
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
		if (Removed || fireTarget == null || !AI.HasLiveTarget || AI.TargetHealth != fireTarget)
		{
			snapshot.FireTarget = null;
			snapshot.FireTargetId = default;
			snapshot.FireState = FireCheck.Unknown;
			snapshot.FireBlockReason = "";
		}
		else if (snapshot.FireState == FireCheck.Reloading && state.Shots > 0 && Gun.State == TankGun.ChamberState.Ready)
		{
			// Recovery can finish after the last attack update of the interval.
			snapshot.FireState = FireCheck.Waiting;
		}

		snapshot.RemembersPlayer = !Removed && Sensor != null && Sensor.HasMemory
			&& Sensor.SelectedTarget != null && Sensor.SelectedTarget.Health == director.Player;
		return snapshot;
	}

	private static NetworkId TargetId(TankHealth health) =>
		health != null && health.Object != null && health.Object.IsValid ? health.Object.Id : default;

	private void ReadFireState(TankAI ai)
	{
		TankHealth target = ai.TargetHealth;
		if (!ReferenceEquals(target, fireTarget))
		{
			fireTarget = target;
			state.FireTarget = target != null ? target.name : null;
			state.FireTargetId = TargetId(target);
		}

		state.FireState = ai.LastFireCheck;
		state.FireBlockReason = state.FireState is FireCheck.AimBlocked or FireCheck.GunBlocked
			or FireCheck.Obstructed or FireCheck.Miss ? ai.AttackBlockReason : "";
		if (ai.IsStationary)
			SetEngagement(ai.HasLiveTarget, state.FireTargetId, "Guard target changed");
	}

	private void OnFireChecked(TankAI ai)
	{
#if UNITY_EDITOR
		using var sample = new TankMeasurement.Scope(TankMeasurement.Op.FireChecked);
#endif
		ReadFireState(ai);
		if (state.FireState is not (FireCheck.Ready or FireCheck.RequestFailed or FireCheck.GunBlocked
			or FireCheck.Obstructed or FireCheck.Miss)) return;

		state.LastCheck = state.FireState;
		state.LastCheckAt = director.Elapsed;
		state.LastCheckTick = director.Tick;
	}

	private void OnFireTraced(TankGun gun, TankGun.FireTrace trace, int request, string reason)
	{
#if UNITY_EDITOR
		using var sample = new TankMeasurement.Scope(TankMeasurement.Op.FireTraced);
#endif
		if (trace != TankGun.FireTrace.Fired || gun.ShotCount == state.LastShotId) return;

		state.FireState = FireCheck.Reloading;
		state.FireBlockReason = "";
		state.LastShotId = gun.ShotCount;
		state.LastShotAt = director.Elapsed;
		state.LastShotTick = director.Tick;
		TankHealth target = AI.TargetHealth;
		state.LastShotTarget = target == fireTarget ? state.FireTarget : target != null ? target.name : null;
		state.LastShotTargetId = TargetId(target);
		state.LastShotEngagementId = state.IsEngaged && state.LastShotTargetId == state.EngagementTargetId
			? state.EngagementId : 0;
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
	}

	private void RecordCombat(TankCombat combat)
	{
		if ((state.CombatState == State.Retreat) != (combat.State == State.Retreat))
			director.Tracker.RecordRetreat(state.Slot, director.Tick, director.Elapsed, combat.State == State.Retreat);

		state.CombatState = combat.State;
		state.StateSince = director.Elapsed;
		state.StateTick = director.Tick;

		// ClearState raises Idle before clearing the target.
		TankTarget target = combat.State == State.Idle ? null : combat.Target;
		bool changed = !ReferenceEquals(target, combatTarget) || targetVersion != combat.TargetVersion;
		if (changed)
		{
			if (!state.IsStationary && target != null)
				SetEngagement(false, default, "Target changed", EngagementEnd.TargetChanged);
			combatTarget = target;
			targetVersion = combat.TargetVersion;
			state.CombatTarget = target != null ? target.name : null;
			state.CombatTargetId = target != null ? TargetId(target.Health) : default;
		}

		// ReturnToPatrol may still reference the old target. A brief loss is not an exit.
		if (state.IsStationary) return;
		bool tracking = target != null && combat.State is State.Approach or State.StopAndFire
			or State.Reposition or State.BackOff or State.WaitForSight or State.MoveToLastSeen or State.CheckSurroundings;
		SetEngagement(tracking, state.CombatTargetId, state.StateReason);
	}

	private EngagementEnd ExitReason(EngagementEnd cause)
	{
		// Death and despawn can clear the weapon or FSM before Removed is raised.
		if (!AI.IsHost) return EngagementEnd.Removed;
		if (AI.Health.Destroyed) return EngagementEnd.Destroyed;
		if (cause != EngagementEnd.TrackingEnded) return cause;

		return state.CombatState switch
		{
			State.Retreat => EngagementEnd.Retreat,
			State.ForcedMove => EngagementEnd.ForcedMove,
			_ => EngagementEnd.TrackingEnded
		};
	}

	private void SetEngagement(bool active, NetworkId target, string reason,
		EngagementEnd cause = EngagementEnd.TrackingEnded)
	{
		if (state.IsEngaged && (!active || state.EngagementTargetId != target))
		{
			// Keep the old target on the exit even if the FSM already cleared it.
			state.IsEngaged = false;
			state.EngagementEndTick = director.Tick;
			state.LastEngagementEnd = ExitReason(active ? EngagementEnd.TargetChanged : cause);
			Record(EnemyEventKind.Disengaged, reason, state.LastEngagementEnd);
			state.EngagementTargetId = default;
		}

		if (!active || state.IsEngaged) return;
		state.IsEngaged = true;
		state.EngagementId++;
		state.EngagementTargetId = target;
		state.EngagementStartTick = director.Tick;
		Record(EnemyEventKind.Engaged, reason);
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
