using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MissionAnnouncement : MonoBehaviour
{
	[SerializeField] private Text label;
	[SerializeField, Min(0.5f)] private float seconds = 3f;

	private readonly Queue<string> pending = new(3);
	private MissionRunner mission;
	private Func<MissionProgress, MissionProgress, string> describe;
	private MissionProgress previous;
	private Font font;
	private float until;

	internal void Bind(MissionRunner source, Func<MissionProgress, MissionProgress, string> describeChange)
	{
		if (mission == source) return;

		Unbind();
		if (source == null || label == null) return;

		mission = source;
		describe = describeChange;
		previous = source.Progress;
		source.ProgressChanged += OnProgressChanged;
	}

	internal void Unbind()
	{
		if (mission != null) mission.ProgressChanged -= OnProgressChanged;

		mission = null;
		describe = null;
		pending.Clear();
		if (label != null) label.enabled = false;
	}

	private void OnProgressChanged(MissionProgress progress)
	{
		string message = describe(previous, progress);
		previous = progress;
		if (string.IsNullOrEmpty(message)) return;

		pending.Enqueue(message);
		if (!label.enabled) ShowNext();
	}

	private void Update()
	{
		if (label != null && label.enabled && Time.unscaledTime >= until) ShowNext();
	}

	private void ShowNext()
	{
		if (pending.Count == 0)
		{
			label.enabled = false;
			return;
		}

		if (font == null)
		{
			font = Font.CreateDynamicFontFromOSFont(new[] { "Malgun Gothic", "Noto Sans KR", "Arial" }, 32);
			if (font != null) label.font = font;
		}

		label.text = pending.Dequeue();
		label.enabled = true;
		until = Time.unscaledTime + seconds;
	}

	private void OnDestroy()
	{
		Unbind();
		if (font != null) Destroy(font);
	}
}
