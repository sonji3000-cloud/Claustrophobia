using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Fusion;
using UnityEngine;
using UnityEngine.UI;

public sealed class LobbyRooms : MonoBehaviour
{
	[SerializeField] private NetworkRunner runner;
	[SerializeField] private RectTransform content;
	[SerializeField] private LobbyRoomRow rowPrefab;
	[SerializeField] private Text status;

	private readonly List<LobbyRoomRow> rows = new();
	private LobbyInput lobby;
	private NetworkDelegates callbacks;
	private CancellationTokenSource joinCancel;
	private Task joinTask;
	private Task stopTask;
	private bool stopping;

	private void Awake() => lobby = GetComponent<LobbyInput>();

	private void Start() => joinTask = OpenLobby();

	private async Task OpenLobby()
	{
		if (runner == null)
		{
			ShowError();
			return;
		}

		callbacks = new NetworkDelegates
		{
			OnSessionListUpdated = OnRoomsChanged,
			OnShutdown = OnLobbyShutdown
		};
		runner.AddCallbacks(callbacks);

		using var cancel = new CancellationTokenSource();
		joinCancel = cancel;
		try
		{
			var result = await runner.JoinSessionLobby(SessionLobby.ClientServer, cancellationToken: cancel.Token);
			if (!result.Ok && !stopping) ShowError();
		}
		catch (Exception error)
		{
			if (!stopping)
			{
				ShowError();
				Debug.LogException(error, this);
			}
		}
		finally
		{
			joinCancel = null;
		}
	}

	internal Task StopLobby()
	{
		if (stopTask != null) return stopTask;
		stopping = true;
		return stopTask = CloseLobby();
	}

	private async Task CloseLobby()
	{
		try
		{
			joinCancel?.Cancel();
			if (joinTask != null) await joinTask;
			if (runner == null) return;

			if (callbacks != null) runner.RemoveCallbacks(callbacks);
			if (!runner.IsShutdown) await runner.Shutdown();
		}
		catch (Exception error)
		{
			Debug.LogException(error, this);
		}
	}

	private async void OnDestroy() => await StopLobby();

	private void OnRoomsChanged(NetworkRunner source, List<SessionInfo> rooms)
	{
		if (stopping || source != runner || !isActiveAndEnabled) return;

		int shown = 0;
		foreach (SessionInfo room in rooms)
		{
			if (!room.IsOpen || !room.IsVisible || (room.MaxPlayers > 0 && room.PlayerCount >= room.MaxPlayers)) continue;

			if (shown == rows.Count)
			{
				LobbyRoomRow newRow = Instantiate(rowPrefab, content);
				newRow.Bind(lobby);
				rows.Add(newRow);
			}

			LobbyRoomRow row = rows[shown++];
			row.Show(room.Name, room.Region, room.PlayerCount, room.MaxPlayers);
			row.gameObject.SetActive(true);
		}

		HideRows(shown);
		status.text = "No open rooms";
		status.gameObject.SetActive(shown == 0);
	}

	private void OnLobbyShutdown(NetworkRunner source, ShutdownReason reason)
	{
		if (source == runner && !stopping) ShowError();
	}

	private void ShowError()
	{
		HideRows(0);
		status.text = "Could not load rooms";
		status.gameObject.SetActive(true);
	}

	private void HideRows(int first)
	{
		for (int i = first; i < rows.Count; i++) rows[i].gameObject.SetActive(false);
	}
}
