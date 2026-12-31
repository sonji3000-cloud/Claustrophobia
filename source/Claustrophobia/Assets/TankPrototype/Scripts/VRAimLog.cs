using System;
using System.Globalization;
using System.IO;
using UnityEngine;

/// <summary>One local CSV for the active VR aim controller, shared across grips.</summary>
internal sealed class VRAimLog : IDisposable
{
	private readonly char[] number = new char[32];
	private StreamWriter writer;
	private double lastSample = double.NegativeInfinity;
	private double nextFlush;
	private bool failed;

	internal void Record(CrewHand.HandSide side, Vector3 angles, Vector2 tilt, Vector2 aim, float interval)
	{
		double now = Time.unscaledTimeAsDouble;
		if (failed || now - lastSample < interval) return;

		try
		{
			if (writer == null) Open();

			WriteNumber(now);
			writer.Write(side == CrewHand.HandSide.Left ? ",Left," : ",Right,");
			WriteNumber(angles.x);
			writer.Write(',');
			WriteNumber(angles.y);
			writer.Write(',');
			WriteNumber(angles.z);
			writer.Write(',');
			WriteNumber(tilt.x);
			writer.Write(',');
			WriteNumber(tilt.y);
			writer.Write(',');
			WriteNumber(aim.x);
			writer.Write(',');
			WriteNumber(aim.y);
			writer.WriteLine();
			lastSample = now;

			if (now < nextFlush) return;
			writer.Flush();
			nextFlush = now + 1d;
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			StopLogging(ex);
		}
	}

	private void Open()
	{
		string folder = Application.isEditor
			? Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Builds", "VRAim"))
			: Path.Combine(Application.persistentDataPath, "VRAim");
		Directory.CreateDirectory(folder);

		string stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
		string path = Path.Combine(folder, $"VRAim_{stamp}.csv");
		writer = new StreamWriter(File.Open(path, FileMode.CreateNew, FileAccess.Write, FileShare.Read));
		writer.WriteLine("Time,Hand,RawX,RawY,RawZ,Roll,Pitch,AimX,AimY");
	}

	private void WriteNumber(double value)
	{
		value.TryFormat(number, out int length, "F4", CultureInfo.InvariantCulture);
		writer.Write(number, 0, length);
	}

	internal void EndGrip()
	{
		if (writer == null || double.IsNegativeInfinity(lastSample)) return;

		lastSample = double.NegativeInfinity;
		try
		{
			writer.Flush();
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			StopLogging(ex);
		}
	}

	private void StopLogging(Exception ex)
	{
		failed = true;
		Debug.LogWarning($"VR aim CSV recording stopped: {ex.Message}");
		Dispose();
	}

	public void Dispose()
	{
		try
		{
			writer?.Dispose();
		}
		catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
		{
			if (!failed) Debug.LogWarning($"VR aim CSV close failed: {ex.Message}");
		}
		writer = null;
	}
}
