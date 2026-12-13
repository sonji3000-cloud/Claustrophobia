using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using UnityEngine;

// Each player keeps the last host snapshot after Fusion unloads the gameplay scenes.
public sealed class GameRecord
{
	private const int ResultSize = sizeof(int) + sizeof(uint) + sizeof(int);

	public static GameRecord Current { get; private set; } = new();

	public int PlaySeconds { get; private set; }
	public int DestroyedTanks { get; private set; }
	public IReadOnlyList<string> Missions { get; private set; } = Array.Empty<string>();
	public uint Completed { get; private set; }
	public bool Succeeded { get; private set; }

	[RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
	internal static void Reset() => Current = new GameRecord();

	// Names follow the bit order of MissionProgress.Completed.
	internal void SetMissions(params string[] names) => Missions = names;

	public bool IsCompleted(int index) =>
		(uint)index < Missions.Count && index < 32 && (Completed & (1u << index)) != 0;

	internal void Capture(int seconds, MissionProgress progress, int destroyed)
	{
		if (Succeeded || progress.Status == MissionStatus.Preparing) return;

		PlaySeconds = seconds;
		Completed = progress.Completed;
		DestroyedTanks = destroyed;
		Succeeded = progress.Status == MissionStatus.Succeeded;
	}

	internal byte[] WriteResult()
	{
		var data = new byte[ResultSize];
		BinaryPrimitives.WriteInt32LittleEndian(data, PlaySeconds);
		BinaryPrimitives.WriteUInt32LittleEndian(data.AsSpan(4), Completed);
		BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(8), DestroyedTanks);
		return data;
	}

	internal bool TryReadResult(ReadOnlySpan<byte> data)
	{
		if (data.Length != ResultSize) return false;

		int seconds = BinaryPrimitives.ReadInt32LittleEndian(data);
		int destroyed = BinaryPrimitives.ReadInt32LittleEndian(data.Slice(8));
		if (seconds < 0 || destroyed < 0) return false;

		PlaySeconds = seconds;
		Completed = BinaryPrimitives.ReadUInt32LittleEndian(data.Slice(4));
		DestroyedTanks = destroyed;
		Succeeded = true;
		return true;
	}
}
