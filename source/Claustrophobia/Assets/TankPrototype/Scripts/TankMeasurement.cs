#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Text;
using Clock = System.Diagnostics.Stopwatch;
using Kind = EnemyEventKind;
using State = TankCombat.CombatState;

// Times only the selected code paths. Collection ends before observers serialize the snapshot.
internal static class TankMeasurement
{
	internal enum Op
	{
		Scanned, Cleared, FireChecked, ChamberChanged, FireTraced, CombatChanged, Removed, Collect,
		Sensor, SensorTick, Lod, Combat, Attack, GunTick, Fire
	}

	internal struct Counter
	{
		public int Count;
		public long Ticks, Peak;

		internal void Add(long elapsed)
		{
			Count++;
			Ticks += elapsed;
			Peak = Math.Max(Peak, elapsed);
		}
	}

	private static readonly Counter[] counters = new Counter[(int)Op.Fire + 1];
	private static readonly bool[] enabled = new bool[counters.Length];

	internal readonly struct Scope : IDisposable
	{
		private readonly int index;
		private readonly long start;

		internal Scope(Op op)
		{
			index = (int)op;
			start = enabled[index] ? Clock.GetTimestamp() : 0;
		}

		public void Dispose()
		{
			if (start != 0) counters[index].Add(Clock.GetTimestamp() - start);
		}

		// Both totals use exactly the same elapsed ticks. Record outside the timed region.
		internal void Finish(ref Counter slot)
		{
			if (start == 0) return;
			long ticks = Clock.GetTimestamp() - start;
			counters[index].Add(ticks);
			slot.Add(ticks);
		}
	}

	internal static void Start(TankExperiment.Settings settings)
	{
		Array.Clear(counters, 0, counters.Length);
		for (int i = 0; i <= (int)Op.Collect; i++) enabled[i] = settings.Report;
		enabled[(int)Op.Sensor] = settings.Sensor;
		enabled[(int)Op.SensorTick] = settings.Sensor;
		enabled[(int)Op.Lod] = settings.Sensor && settings.PatrolLod;
		enabled[(int)Op.Combat] = settings.Combat;
		// Fire is nested in GunTick. Only Attack and GunTick are additive.
		enabled[(int)Op.Attack] = enabled[(int)Op.GunTick] = enabled[(int)Op.Fire] = settings.Weapons;
	}

	internal static void Stop() => Array.Clear(enabled, 0, enabled.Length);

	internal static void Write(StringBuilder rows, string key)
	{
		for (int i = 0; i < counters.Length; i++)
		{
			if (!enabled[i]) continue;
			Counter c = counters[i];
			rows.AppendLine($"{key}\t{(Op)i}\t{c.Count}\t{c.Ticks}\t{c.Peak}");
		}
		Array.Clear(counters, 0, counters.Length);
	}
}

// Subscribe directly to the tank, independently of EnemyReport. Keep callback order per slot.
internal sealed class TankObserver
{
	private readonly TankAI ai;
	private readonly int initialShots;
	private readonly List<(Kind Kind, int Tick)> source = new(32);
	private bool visible, seen;
	private int shots;
	internal int Scans { get; private set; }
	internal int Count => source.Count;

	internal TankObserver(TankAI tank)
	{
		ai = tank;
		initialShots = ai.Gun.ShotCount;
		ai.Sensor.Scanned += OnScan;
		ai.Sensor.Cleared += OnClear;
		ai.Combat.StateChanged += OnCombat;
		ai.Gun.FireTraced += OnFire;
		ai.Gun.StateChanged += OnChamber;
		ai.FireChecked += OnCheck;
		ai.Removed += OnRemove;
	}

	internal void Detach()
	{
		ai.Sensor.Scanned -= OnScan;
		ai.Sensor.Cleared -= OnClear;
		ai.Combat.StateChanged -= OnCombat;
		ai.Gun.FireTraced -= OnFire;
		ai.Gun.StateChanged -= OnChamber;
		ai.FireChecked -= OnCheck;
		ai.Removed -= OnRemove;
	}

	private void Add(Kind kind) => source.Add((kind, ai.Runner.Tick.Raw));
	private void OnClear() => UpdateSight(false);
	private void OnChamber(TankGun.ChamberState state) => Add(Kind.Chamber);
	private void OnCheck(TankAI tank) => Add(Kind.FireCheck);
	private void OnCombat(TankCombat combat, State previous, string reason) => Add(Kind.Combat);
	private void OnRemove(TankAI tank) => Add(Kind.Removed);

	private void OnScan(TankSensor sensor)
	{
		Scans++;
		UpdateSight(sensor.CandidateCount == 1 && sensor.ReadCandidate(0).State == TankSensor.SightState.Visible);
	}

	private void UpdateSight(bool value)
	{
		if (value && !visible)
		{
			Add(seen ? Kind.Reacquired : Kind.Found);
			seen = true;
		}
		if (!value && visible) Add(Kind.Lost);
		visible = value;
	}

	private void OnFire(TankGun gun, TankGun.FireTrace trace, int request, string reason)
	{
		if (trace != TankGun.FireTrace.Fired) return;
		Add(Kind.Fired);
		shots++;
	}

	internal int Verify(in EnemySnapshot snap, StringBuilder rows, string key, int startTick)
	{
		int errors = Math.Abs(source.Count - snap.Events.Count);
		for (int i = 0; i < source.Count; i++)
		{
			var (kind, tick) = source[i];
			rows.AppendLine($"{key}\t{i}\t{tick - startTick}\t{kind}");
			if (i < snap.Events.Count && (snap.Events[i].Kind != kind || snap.Events[i].Tick != tick)) errors++;
		}

		if (snap.Shots != shots || shots != ai.Gun.ShotCount - initialShots) errors++;
		if (snap.CombatState != ai.Combat.State || snap.Chamber != ai.Gun.State || snap.IsVisible != visible) errors++;
		source.Clear();
		Scans = 0;
		return errors;
	}
}
#endif
