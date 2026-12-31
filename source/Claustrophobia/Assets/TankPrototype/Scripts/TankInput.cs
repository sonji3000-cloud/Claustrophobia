using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;

/// <summary>Routes keyboard, mouse and gripped controller input to TankControl.</summary>
[DisallowMultipleComponent]
[DefaultExecutionOrder(20)]
[RequireComponent(typeof(TankControl))]
public sealed class TankInput : MonoBehaviour
{
	[SerializeField, Min(0f)] private float leverChangeRate = 1f;

	[Header("VR aim (degrees)")]
	[FormerlySerializedAs("tiltDeadZone")]
	[FormerlySerializedAs("rollDeadZone")]
	[Tooltip("Stop turret rotation within this much controller yaw around the grip's Y axis.")]
	[SerializeField, Range(0f, 15f)] private float yawDeadZone = 2f;
	[Tooltip("Stop gun elevation within this much controller X tilt.")]
	[SerializeField, Range(0f, 15f)] private float pitchDeadZone = 2f;
	[Tooltip("Extra tilt beyond each dead zone required to start or reverse motion.")]
	[SerializeField, Range(0f, 5f)] private float tiltHysteresis = 1f;
	[Tooltip("Ignore changes smaller than this while moving, measured from the last accepted tilt.")]
	[SerializeField, Range(0f, 3f)] private float tiltNoise = 0.5f;
	[Tooltip("Controller tilt in degrees for full turret or gun speed.")]
	[SerializeField, Range(1f, 90f)] private float fullTilt = 25f;

	[Header("VR Aim CSV")]
	[Tooltip("Record only the controller holding the gunner's joystick on this PC.")]
	[SerializeField] private bool enableVRAimLog = true;
	[Tooltip("Seconds between samples. Set to zero to record every input frame.")]
	[SerializeField, Min(0f)] private float logInterval = 0.05f;

	[Header("References")]
	[SerializeField] private TankControl control;
	[SerializeField] private TankTestMode testMode;
	[SerializeField] private CrewSeats seats;
	[SerializeField] private CrewInteract interaction;

	private TankCrewRegistry crewRegistry;
	private CrewHand tiltHand;
	private Vector2 acceptedTilt;
	private VRAimLog aimLog;
	private bool inputReady;
	private bool spaceHeld;
	private bool enterHeld;
	private bool bound;
	private bool disconnected;
	private uint inputVersion;

#if UNITY_EDITOR
	private bool trialInput;
#endif

	public bool IsBound => bound;
	public bool IsInputReady => inputReady && control != null && inputVersion == control.InputVersion;
	public bool CanInput => isActiveAndEnabled && CanRead;
	private bool CanRead => !disconnected && control != null && control.CanInput;

	/// <summary>Invalid targets leave the previous binding unchanged.</summary>
	public bool Bind(CrewSeats nextSeats, CrewInteract nextInteraction, TankTestMode nextMode)
	{
		if (nextSeats == null || nextInteraction == null || nextMode == null
			|| nextSeats.gameObject != nextInteraction.gameObject) return false;
		if (seats == nextSeats && interaction == nextInteraction && testMode == nextMode && !disconnected)
		{
			bound = true;
			return true;
		}

		if (isActiveAndEnabled)
		{
			SuspendInput();
			if (testMode != null) testMode.StopSight();
		}
		else inputReady = false;
		seats = nextSeats;
		interaction = nextInteraction;
		testMode = nextMode;
		bound = true;
		disconnected = false;
		return true;
	}

	public void Unbind()
	{
		if (disconnected) return;
		SuspendInput();
		if (testMode != null) testMode.StopSight();
		seats = null;
		interaction = null;
		testMode = null;
		bound = false;
		disconnected = true;
	}

	private void Awake()
	{
		control = GetComponent<TankControl>();
		crewRegistry = GetComponent<TankCrewRegistry>();
	}

	private void Update()
	{
		if (!enableVRAimLog && aimLog != null) CloseAimLog();

#if UNITY_EDITOR
		if (trialInput) return;
#endif
		if (!CanRead)
		{
			if (testMode != null) testMode.StopSight();
			if (inputReady) SuspendInput();
			return;
		}

		if (testMode != null && testMode.IsObserving) return;

		Keyboard keyboard = Keyboard.current;
		if (!Application.isFocused || (keyboard == null && AimHand == null))
		{
			if (inputReady) SuspendInput();
			inputReady = false;
			return;
		}

		ReadInput(keyboard);
	}

	private void ReadInput(Keyboard keyboard)
	{
		if (inputVersion != control.InputVersion)
		{
			inputVersion = control.InputVersion;
			inputReady = false;
		}

		if (keyboard == null) inputReady = false;
		else if (!inputReady)
		{
			spaceHeld = keyboard.spaceKey.isPressed;
			enterHeld = keyboard.enterKey.isPressed;
			inputReady = !keyboard.anyKey.isPressed;
			if (!inputReady && AimHand == null) return;
		}

		bool firePressed = false;
		if (inputReady)
		{
			firePressed = keyboard.enterKey.isPressed && !enterHeld;
			enterHeld = keyboard.enterKey.isPressed;
			ReadSeat(keyboard);
		}

		if (interaction != null && interaction.isActiveAndEnabled) interaction.RefreshSelection();
		if (inputReady) ReadUse(keyboard);

		if (control == null || !control.isActiveAndEnabled)
		{
			if (testMode != null) testMode.StopSight();
			return;
		}

		float dt = Time.deltaTime;
		if (inputReady) ReadLevers(keyboard, dt);
		Vector2 aim = ReadAim(inputReady ? keyboard : null);

		if (testMode != null && testMode.IsInterior)
		{
			control.ApplyAim(interaction, aim.x, aim.y, dt);
			ReadZoom();
			if (firePressed) control.RequestFire(interaction);
			return;
		}

		// Apply local pitch before the weapon reads the muzzle direction.
		control.ApplyAim(aim.x, aim.y, dt);
		ReadWeapon(keyboard, firePressed);

		ReadView(keyboard);
	}

	private void LateUpdate()
	{
#if UNITY_EDITOR
		if (trialInput) return;
#endif
		if (!inputReady || !CanRead || !Application.isFocused) return;

		ReadLook(Mouse.current);
	}

#if UNITY_EDITOR
	internal void SetTrialInput(bool active)
	{
		SuspendInput();
		trialInput = active;
	}
#endif

	private void ReadLook(Mouse mouse)
	{
		if (!CanRead) return;

		if (testMode != null && testMode.IsInterior)
		{
			if (!testMode.IsUsingSight) return;

			if (testMode.SetDrag(mouse != null && mouse.rightButton.isPressed))
				control.Look(mouse.delta.ReadValue());
			testMode.ReadSightTarget(mouse);
			return;
		}

		if (mouse == null || !mouse.rightButton.isPressed) return;

		control.Look(mouse.delta.ReadValue());
	}

	public void SuspendInput()
	{
		ResetInput();
		if (interaction != null) interaction.StopUse();
		if (control != null)
		{
			control.EndDrive(interaction);
		}
	}

	public void ResetInput()
	{
		inputReady = false;
		aimLog?.EndGrip();
		tiltHand = null;
		acceptedTilt = Vector2.zero;
		if (control == null || !Application.isPlaying) return;

		control.EndAim(interaction);
		control.ApplyAim(0f, 0f, 0f);
	}

	private void ReadSeat(Keyboard keyboard)
	{
		if (crewRegistry != null && keyboard.f10Key.wasPressedThisFrame)
		{
			crewRegistry.RequestSwap();
			return;
		}

		TankCrew.Role role;
		if (keyboard.digit1Key.wasPressedThisFrame) role = TankCrew.Role.Driver;
		else if (keyboard.digit2Key.wasPressedThisFrame) role = TankCrew.Role.Gunner;
		else if (keyboard.digit3Key.wasPressedThisFrame) role = TankCrew.Role.Commander;
		else return;

		if (crewRegistry != null) crewRegistry.RequestSeat(role);
		else if (seats != null && seats.isActiveAndEnabled) seats.RequestSeat(role);
	}

	private void ReadUse(Keyboard keyboard)
	{
		bool pressed = keyboard.spaceKey.isPressed && !spaceHeld;
		spaceHeld = keyboard.spaceKey.isPressed;
		if (interaction == null || !interaction.isActiveAndEnabled) return;

		if (keyboard.escapeKey.wasPressedThisFrame)
		{
			if (interaction.Active != null) interaction.StopUse();
			else if (interaction.Carry != null) interaction.Carry.ReturnRound();
			return;
		}
		if (!pressed) return;

		if (interaction.Active != null) interaction.StopUse();
		else interaction.TryUse(interaction.Selected);
	}

	private CrewHand AimHand
	{
		get
		{
			if (testMode == null || !testMode.IsInterior || interaction == null) return null;
			CrewGrip grip = interaction.PrimaryGrip;
			return grip != null && grip.Device == control.AimDevice ? grip.Holder : null;
		}
	}

	private Vector2 ReadAim(Keyboard keyboard)
	{
		CrewHand hand = AimHand;
		if (hand != tiltHand)
		{
			aimLog?.EndGrip();
			tiltHand = hand;
			acceptedTilt = Vector2.zero;
		}

		if (hand != null)
		{
			Vector2 tilt = hand.ReadTilt(out Vector3 angles);
			Vector2 aim = new Vector2(
				ScaleTilt(tilt.x, yawDeadZone, ref acceptedTilt.x),
				ScaleTilt(tilt.y, pitchDeadZone, ref acceptedTilt.y));

			if (enableVRAimLog)
			{
				aimLog ??= new VRAimLog();
				aimLog.Record(hand.Side, angles, tilt, aim, logInterval);
			}

			return aim;
		}

		float turret = keyboard == null ? 0f
			: (keyboard.rightArrowKey.isPressed ? 1f : 0f) - (keyboard.leftArrowKey.isPressed ? 1f : 0f);
		float barrel = keyboard == null ? 0f
			: (keyboard.upArrowKey.isPressed ? 1f : 0f) - (keyboard.downArrowKey.isPressed ? 1f : 0f);

		return new Vector2(turret, barrel);
	}

	private float ScaleTilt(float degrees, float deadZone, ref float accepted)
	{
		float limit = Mathf.Max(fullTilt, deadZone + 0.1f);
		float magnitude = Mathf.Abs(degrees);
		bool continuing = degrees * accepted > 0f;

		// Stop immediately at neutral. A stopped or reversed axis must clear the outer threshold.
		if (magnitude <= deadZone || (!continuing && magnitude <= deadZone + tiltHysteresis && magnitude < limit))
		{
			accepted = 0f;
			return 0f;
		}

		if (!continuing || magnitude >= limit || Mathf.Abs(degrees - accepted) >= tiltNoise)
			accepted = Mathf.Clamp(degrees, -limit, limit);

		return Mathf.Sign(accepted) * Mathf.InverseLerp(deadZone, limit, Mathf.Abs(accepted));
	}

	private void ReadZoom()
	{
		Mouse mouse = Mouse.current;
		if (mouse == null) return;

		// The project's Input System normalizes each scroll tick to one unit.
		float steps = mouse.scroll.ReadValue().y;
		if (steps != 0f) control.ZoomSight(interaction, steps);
	}

	private void ReadWeapon(Keyboard keyboard, bool firePressed)
	{
		if (keyboard == null) return;

		if (firePressed) control.RequestFire(interaction);
		else if (keyboard.rKey.wasPressedThisFrame) control.RequestInsert();
		else if (keyboard.tKey.wasPressedThisFrame) control.RequestClose();
		else if (keyboard.yKey.wasPressedThisFrame) control.RequestOpenEmpty();
	}

	private void ReadLevers(Keyboard keyboard, float dt)
	{
		if (keyboard == null || !control.CanDrive(interaction)) return;

		if (keyboard.xKey.isPressed)
		{
			control.SetLeverInputs(interaction, 0f, 0f);
			return;
		}

		bool hasPreset = TryReadPreset(keyboard, out Vector2 preset);
		float step = leverChangeRate * dt;
		float left = control.LeftLever;
		float right = control.RightLever;

		if (keyboard.qKey.isPressed) left = 0f;
		else if (hasPreset) left = preset.x;
		else
		{
			float axis = (keyboard.wKey.isPressed ? 1f : 0f) - (keyboard.sKey.isPressed ? 1f : 0f);
			left += axis * step;
		}

		if (keyboard.uKey.isPressed) right = 0f;
		else if (hasPreset) right = preset.y;
		else
		{
			float axis = (keyboard.iKey.isPressed ? 1f : 0f) - (keyboard.kKey.isPressed ? 1f : 0f);
			right += axis * step;
		}

		control.SetLeverInputs(interaction, left, right);
	}

	private static bool TryReadPreset(Keyboard keyboard, out Vector2 levers)
	{
		if (keyboard.numpad1Key.wasPressedThisFrame) levers = new Vector2(1f, 1f);
		else if (keyboard.numpad2Key.wasPressedThisFrame) levers = new Vector2(1f, 0.3f);
		else if (keyboard.numpad3Key.wasPressedThisFrame) levers = new Vector2(1f, -1f);
		else if (keyboard.numpad4Key.wasPressedThisFrame) levers = new Vector2(-1f, 1f);
		else if (keyboard.numpad5Key.wasPressedThisFrame) levers = new Vector2(-1f, -1f);
		else if (keyboard.numpad6Key.wasPressedThisFrame) levers = new Vector2(-1f, -0.3f);
		else
		{
			levers = Vector2.zero;
			return false;
		}

		return true;
	}

	private void ReadView(Keyboard keyboard)
	{
		if (keyboard == null) return;

		if (keyboard.f3Key.wasPressedThisFrame) control.SwitchView(2);
		else if (keyboard.f4Key.wasPressedThisFrame) control.SwitchView(3);
	}

	private void OnEnable()
	{
		inputReady = false;
	}

	private void OnApplicationFocus(bool focused)
	{
		inputReady = false;
		if (!focused) SuspendInput();
	}

	private void OnDisable()
	{
		CloseAimLog();
		inputReady = false;
		SuspendInput();
	}

	private void CloseAimLog()
	{
		aimLog?.Dispose();
		aimLog = null;
	}
}
