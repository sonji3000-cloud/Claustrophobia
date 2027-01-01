using System;
using System.Collections.Generic;
using Fusion;
using Action = EngagementAction;
using Kind = PlayerCombatEventKind;

/// <summary>One host run. Events arrive in simulation order, independently of periodic report collection.</summary>
internal sealed class EngagementTracker
{
	private readonly NetworkId player;
	private readonly EngagementState[] tanks;
	private readonly Dictionary<NetworkId, int> slots;
	private readonly Queue<EngagementChange> pending;
	private readonly EngagementChange[] recent = new EngagementChange[12];
	private int next;
	private int lastShot;
	private TeamEngagement team;

	internal TeamEngagement Team => team;
	internal int RecentCount { get; private set; }

	internal EngagementTracker(int capacity, NetworkId player)
	{
		this.player = player;
		tanks = new EngagementState[capacity];
		slots = new Dictionary<NetworkId, int>(capacity);
		pending = new Queue<EngagementChange>(capacity * 2 + 8);
		team.StartedAt = team.EndedAt = -1d;
		team.LastContactAt = team.LastEnemyShotAt = team.LastPlayerShotAt = team.LastPlayerHitAt = -1d;
	}

	internal void Register(int slot, NetworkId id, string name, bool marked)
	{
		slots.Add(id, slot);
		ref EngagementState tank = ref tanks[slot];
		tank.EnemyId = id;
		tank.Name = name;
		tank.StartedAt = tank.EndedAt = tank.LastMarkedAt = -1d;
		tank.LastEnemyShotAt = tank.LastPlayerShotAt = tank.LastPlayerHitAt = -1d;
		if (marked) tank.Evidence = PlayerEvidence.Marked;
	}

	internal bool TryGet(int slot, out EngagementState tank)
	{
		tank = (uint)slot < tanks.Length ? tanks[slot] : default;
		return tank.EnemyId.IsValid;
	}

	internal bool TryGetRecent(int index, out EngagementChange change)
	{
		bool valid = (uint)index < RecentCount;
		change = valid ? recent[(next + recent.Length - 1 - index) % recent.Length] : default;
		return valid;
	}

	internal void Record(int slot, in EnemyEvent item)
	{
		Action action;
		switch (item.Kind)
		{
			case EnemyEventKind.Engaged: action = Action.Enter; break;
			case EnemyEventKind.Disengaged: action = Action.Leave; break;
			case EnemyEventKind.Fired: action = Action.EnemyFire; break;
			case EnemyEventKind.Removed: action = Action.Remove; break;
			default: return; // Lost/Reacquired do not decide participation.
		}

		if (action != Action.Remove && (!player.IsValid || item.TargetId != player)) return;
		pending.Enqueue(new EngagementChange
		{
			Action = action, Slot = slot, Tick = item.Tick, At = item.At,
			EngagementId = item.EngagementId, EndReason = item.EndReason, ShotId = item.ShotId
		});
	}

	internal void RecordRetreat(int slot, int tick, double at, bool retreating)
	{
		pending.Enqueue(new EngagementChange
		{
			Action = retreating ? Action.Retreat : Action.StopRetreat, Slot = slot, Tick = tick, At = at
		});
	}

	internal void Record(in PlayerCombatEvent item)
	{
		NetworkId target = item.Kind == Kind.Fired ? item.Shot.PredictedTarget : item.TargetId;
		int slot = slots.TryGetValue(target, out int index) ? index : -1;
		Action action = item.Kind switch
		{
			Kind.TargetMarked => Action.Mark,
			Kind.TargetCleared => Action.ClearMark,
			Kind.Fired => Action.PlayerFire,
			_ => slot < 0 ? Action.Miss : Action.Hit
		};
		pending.Enqueue(new EngagementChange
		{
			Action = action, Slot = slot, Tick = item.Tick, At = item.At,
			ShotId = item.Shot.ShotId, FiredAt = item.Shot.FiredAt, Destroyed = item.Destroyed
		});
	}

	internal void Advance(int tick, double now, bool final = false)
	{
		while (pending.Count > 0)
		{
			EngagementChange first = pending.Peek();
			if (!final && first.Tick >= tick) break;

			AdvanceClock(first.At);
			bool continuing = team.IsEngaged;
			do
			{
				Apply(pending.Dequeue(), continuing);
			}
			while (pending.Count > 0 && pending.Peek().Tick == first.Tick);

			// All changes on this tick share one boundary, including the last exit and a new arrival.
			team.PeakCount = Math.Max(team.PeakCount, team.ThreatCount);
			if (!team.IsEngaged && team.Id != 0 && team.EndedAt < 0d) team.EndedAt = first.At;
		}
		AdvanceClock(now);
	}

	private void AdvanceClock(double now)
	{
		if (now <= team.At) return;
		double delta = now - team.At;
		if (team.ThreatCount >= 2) team.OverlapTime += delta;
		if (team.AttackCount > 0) team.AttackTime += delta;
		if (team.AttackCount >= 2) team.AttackOverlapTime += delta;
		team.At = now;
	}

	private void Apply(EngagementChange change, bool continuing)
	{
		if (change.Action == Action.PlayerFire)
		{
			lastShot = change.ShotId;
			team.LastPlayerShotAt = change.At;
		}

		if (change.Slot >= 0)
		{
			ref EngagementState tank = ref tanks[change.Slot];
			Count(in tank, -1);
			ApplyToTank(ref tank, ref change, continuing);
			Count(in tank, 1);
		}

		recent[next] = change;
		next = (next + 1) % recent.Length;
		if (RecentCount < recent.Length) RecentCount++;
	}

	// Only active participants contribute time. A hit on an unalerted or retreating tank is a point event.
	private void Count(in EngagementState tank, int delta)
	{
		if (!tank.IsEngaged) return;
		team.ThreatCount += delta;
		if (tank.EnemyFired) team.AttackerCount += delta;
		if (tank.PlayerHit) team.PlayerAttackCount += delta;
		if (tank.EnemyFired && tank.PlayerHit) team.MutualAttackCount += delta;
	}

	private void ApplyToTank(ref EngagementState tank, ref EngagementChange change, bool continuing)
	{
		switch (change.Action)
		{
			case Action.Enter:
				if (!tank.Removed && !tank.IsEngaged) Enter(ref tank, ref change, continuing);
				break;
			case Action.Leave:
				if (tank.IsEngaged && change.EngagementId == tank.EngagementId) Leave(ref tank, change);
				break;
			case Action.Remove:
				if (tank.IsEngaged) Leave(ref tank, change);
				tank.Removed = true;
				tank.Retreating = false;
				tank.Evidence &= ~PlayerEvidence.Marked;
				break;
			case Action.Retreat:
			case Action.StopRetreat:
				tank.Retreating = change.Action == Action.Retreat;
				break;
			case Action.EnemyFire:
				team.LastEnemyShotAt = team.LastContactAt = tank.LastEnemyShotAt = change.At;
				if (!tank.IsEngaged || change.EngagementId == tank.EngagementId) tank.EnemyFired = true;
				break;
			case Action.Mark:
				tank.Evidence |= PlayerEvidence.Marked;
				team.LastContactAt = tank.LastMarkedAt = change.At;
				break;
			case Action.ClearMark:
				tank.Evidence &= ~PlayerEvidence.Marked;
				break;
			case Action.PlayerFire:
			case Action.Hit:
				PlayerAttack(ref tank, ref change);
				break;
		}
	}

	private void Enter(ref EngagementState tank, ref EngagementChange change, bool continuing)
	{
		if (team.Id == 0 || team.EndedAt >= 0d)
		{
			team.Id++;
			team.StartedAt = change.At;
			team.EndedAt = -1d;
			team.OverlapTime = team.AttackTime = team.AttackOverlapTime = 0d;
			team.PeakCount = team.JoinedCount = team.RejoinedCount = 0;
		}

		if (tank.TeamId == team.Id)
		{
			change.Action = Action.Return;
			team.RejoinedCount++;
		}
		else if (continuing)
		{
			change.Action = Action.Join;
			team.JoinedCount++;
		}

		// Preserve a player's action on the same tick regardless of callback order.
		bool sameHit = tank.HitTick == change.Tick && tank.PlayerHit;
		bool samePrediction = tank.PredictionTick == change.Tick
			&& (tank.Evidence & PlayerEvidence.PredictedShot) != 0;
		tank.Evidence &= PlayerEvidence.Marked;
		if (sameHit) tank.Evidence |= PlayerEvidence.Hit;
		if (samePrediction) tank.Evidence |= PlayerEvidence.PredictedShot;
		tank.PreviousExitShot = tank.ShotAtExit;
		tank.PlayerActedAfterExit = false;
		tank.EngagementId = change.EngagementId;
		tank.TeamId = team.Id;
		tank.IsEngaged = true;
		tank.EnemyFired = tank.AfterRetreat = tank.Retreating = false;
		tank.StartedAt = team.LastContactAt = change.At;
		tank.EndedAt = -1d;
		tank.EndReason = EngagementEnd.None;
	}

	private void Leave(ref EngagementState tank, in EngagementChange change)
	{
		tank.IsEngaged = false;
		tank.EndedAt = change.At;
		tank.EndReason = change.EndReason;
		tank.ShotAtExit = lastShot;
		// A second interval can start on this very tick. Only actions after this exit can carry over.
		tank.HitTick = tank.PredictionTick = int.MinValue;
	}

	private void PlayerAttack(ref EngagementState tank, ref EngagementChange change)
	{
		bool hit = change.Action == Action.Hit;
		if (hit) team.LastPlayerHitAt = tank.LastPlayerHitAt = change.At;
		tank.LastPlayerShotAt = Math.Max(tank.LastPlayerShotAt, change.FiredAt);
		bool beforeExit = change.ShotId <= tank.ShotAtExit;
		bool causedExit = change.Destroyed && tank.EndReason == EngagementEnd.Destroyed
			&& tank.EndedAt == change.At && change.ShotId > tank.PreviousExitShot;
		change.Late = beforeExit && !causedExit;
		change.AfterRetreat = !beforeExit && (tank.EndReason == EngagementEnd.Retreat || tank.Retreating);

		// An old shell may finish after a new engagement or a new unilateral attack.
		if (beforeExit && (tank.IsEngaged || tank.PlayerActedAfterExit || change.ShotId <= tank.PreviousExitShot))
			return;

		if (!change.Late) team.LastContactAt = change.At;
		if (!beforeExit && !tank.IsEngaged)
		{
			if (tank.EngagementId != 0 && !tank.PlayerActedAfterExit)
			{
				tank.EnemyFired = false;
				tank.Evidence &= PlayerEvidence.Marked;
			}
			tank.PlayerActedAfterExit = true;
			tank.AfterRetreat = change.AfterRetreat;
		}

		if (hit)
		{
			if (!beforeExit) tank.HitTick = change.Tick;
			tank.Evidence |= PlayerEvidence.Hit;
			if (change.Destroyed) tank.Evidence |= PlayerEvidence.Destroyed;
		}
		else
		{
			tank.PredictionTick = change.Tick;
			tank.Evidence |= PlayerEvidence.PredictedShot;
		}
	}
}
