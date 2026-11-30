using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

public sealed class LobbyRoomRow : MonoBehaviour
{
	[SerializeField] private Text roomName;
	[SerializeField] private Text playerCount;

	private string fullName;

	internal void Show(string name, int players, int maxPlayers)
	{
		if (fullName != name)
		{
			fullName = name;
			roomName.text = FitName(name);
		}

		playerCount.text = maxPlayers > 0 ? $"{players}/{maxPlayers}" : players.ToString();
	}

	private string FitName(string name)
	{
		var rect = roomName.rectTransform.rect;
		var settings = roomName.GetGenerationSettings(rect.size);
		settings.horizontalOverflow = HorizontalWrapMode.Overflow;
		var generator = roomName.cachedTextGeneratorForLayout;
		float width = rect.width * roomName.pixelsPerUnit;

		if (generator.GetPreferredWidth(name, settings) <= width) return name;

		int[] offsets = StringInfo.ParseCombiningCharacters(name);
		int low = 0;
		int high = offsets.Length - 1;
		while (low < high)
		{
			int mid = (low + high + 1) / 2;
			string prefix = name.Substring(0, offsets[mid]) + "…";
			if (generator.GetPreferredWidth(prefix, settings) <= width) low = mid;
			else high = mid - 1;
		}

		return name.Substring(0, offsets[low]) + "…";
	}
}
