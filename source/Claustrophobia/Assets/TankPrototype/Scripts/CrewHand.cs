using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.InputSystem.XR;

/// <summary>Local controller cube in the seated camera's coordinate system.</summary>
[DisallowMultipleComponent]
[RequireComponent(typeof(BoxCollider), typeof(Rigidbody), typeof(MeshRenderer))]
public sealed class CrewHand : MonoBehaviour
{
	public enum HandSide { Left, Right }

	[SerializeField] private HandSide side;
	[SerializeField] private CrewInteract interaction;
	[SerializeField] private InputActionReference grip;

	private readonly List<CrewGrip> contacts = new List<CrewGrip>(2);
	private XRController controller;
	private XRHMD headset;
	private Quaternion gripRotation;
	private MeshRenderer visual;
	private BoxCollider sensor;

	public HandSide Side => side;
	public CrewInteract Interaction => interaction;
	public CrewGrip Holding => interaction != null ? interaction.GetGrip(side) : null;

	private void Awake()
	{
		visual = GetComponent<MeshRenderer>();
		sensor = GetComponent<BoxCollider>();
		Hide();
	}

	private void OnEnable()
	{
		if (interaction == null || grip == null || grip.action == null)
		{
			enabled = false;
			return;
		}

		FindDevices();
		InputSystem.onDeviceChange += OnDeviceChange;
		InputSystem.onAfterUpdate += OnAfterInput;
		grip.action.Enable();
	}

	private void FindDevices()
	{
		headset = InputSystem.GetDevice<XRHMD>();
		controller = side == HandSide.Left ? XRController.leftHand : XRController.rightHand;
	}

	private void OnDeviceChange(InputDevice device, InputDeviceChange change)
	{
		if (device is not XRController && device is not XRHMD) return;
		if (device == controller || device == headset) Hide();
		FindDevices();
	}

	private void Update()
	{
		if (Application.isFocused) ReadController();
	}

	private void OnApplicationFocus(bool focused)
	{
		if (!focused) Hide();
	}

	private bool CanTrack => controller != null && headset != null && controller.isTracked.isPressed
		&& headset.isTracked.isPressed
		&& (headset.trackingState.ReadValue() & (int)UnityEngine.XR.InputTrackingState.Rotation) != 0;

	private void OnAfterInput()
	{
		// Match the camera's late pose without processing grip input twice.
		if (InputState.currentUpdateType == InputUpdateType.BeforeRender && sensor.enabled && CanTrack)
			ApplyPose();
	}

	private void ApplyPose()
	{
		// The existing interior camera is at seated eye height, even with floor tracking.
		Quaternion inverse = Quaternion.Inverse(headset.centerEyeRotation.ReadValue());
		Vector3 offset = controller.devicePosition.ReadValue() - headset.centerEyePosition.ReadValue();
		transform.SetLocalPositionAndRotation(inverse * offset, inverse * controller.deviceRotation.ReadValue());
	}

	private void ReadController()
	{
		if (!CanTrack || !interaction.CanSelect || interaction.IsObserving)
		{
			if (sensor.enabled) Hide();
			return;
		}

		ApplyPose();
		if (!sensor.enabled)
		{
			visual.enabled = true;
			sensor.enabled = true;
		}

		InputAction action = grip.action;
		if (Holding != null)
		{
			if (!action.IsPressed() || action.activeControl?.device != controller) Release();
			return;
		}

		if (action.WasPressedThisFrame() && action.IsPressed() && action.activeControl?.device == controller)
			TryGrip();
	}

	private void OnTriggerEnter(Collider other)
	{
		if (sensor.enabled && other.TryGetComponent(out CrewGrip target) && !contacts.Contains(target))
			contacts.Add(target);
	}

	private void OnTriggerExit(Collider other)
	{
		if (other.TryGetComponent(out CrewGrip target)) contacts.Remove(target);
	}

	private void TryGrip()
	{
		CrewGrip nearest = null;
		float distance = float.PositiveInfinity;
		for (int i = 0; i < contacts.Count; i++)
		{
			CrewGrip target = contacts[i];
			if (target == null || !target.CanGrip(sensor)) continue;

			float sqr = (target.transform.position - transform.position).sqrMagnitude;
			if (sqr >= distance) continue;
			nearest = target;
			distance = sqr;
		}

		if (nearest == null || !nearest.TryGrip(this)) return;

		gripRotation = controller.deviceRotation.ReadValue();
	}

	internal Vector2 ReadTilt(out Vector3 angles)
	{
		Quaternion rotation = controller.deviceRotation.ReadValue();
		angles = rotation.eulerAngles; // Raw CSV columns only.

		// Roll around the controller's forward axis must not steer either input.
		Quaternion relative = Quaternion.Inverse(gripRotation) * rotation;
		Vector3 forward = relative * Vector3.forward;

		// Keep yaw neutral at vertical and avoid a 180-degree turn when pitch crosses it.
		float yaw = forward.x * forward.x + forward.z * forward.z > 0.0001f
			? Mathf.Atan2(forward.x, Mathf.Abs(forward.z)) : 0f;
		float pitch = -Mathf.Asin(Mathf.Clamp(forward.y, -1f, 1f));
		return new Vector2(yaw, pitch) * Mathf.Rad2Deg;
	}

	internal void Release()
	{
		if (Holding != null && Holding.Holder == this) interaction.ReleaseGrip(side);
	}

	private void Hide()
	{
		Release();
		contacts.Clear();
		sensor.enabled = false;
		visual.enabled = false;
	}

	private void OnDisable()
	{
		InputSystem.onDeviceChange -= OnDeviceChange;
		InputSystem.onAfterUpdate -= OnAfterInput;
		if (grip != null) grip.action?.Disable();
		Hide();
	}
}
