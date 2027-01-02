using Fusion;
using Photon.Realtime;
using Photon.Voice.Fusion;
using UnityEngine;

public sealed class CrewVoiceClient : FusionVoiceClient
{
	[SerializeField] private string voiceRegion = "asia";

	public override bool ConnectUsingSettings(AppSettings overwriteSettings = null)
	{
		// Fusion can select kr or jp, which this Voice app does not serve.
		AppSettings settings = overwriteSettings ?? Settings;
		if (settings != null && !string.IsNullOrWhiteSpace(voiceRegion))
			settings.FixedRegion = voiceRegion;

		return base.ConnectUsingSettings(settings);
	}

	protected override string GetVoiceRoomName()
	{
		// Equal session names in different Fusion regions must stay separate.
		string region = GetComponent<NetworkRunner>().SessionInfo.Region;
		return $"{region}_{base.GetVoiceRoomName()}";
	}
}
