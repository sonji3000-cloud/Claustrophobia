using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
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
	private Vector3 gripUp;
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

	private void ReadController()
	{
		if (controller == null || headset == null || !controller.isTracked.isPressed
			|| !headset.isTracked.isPressed || !interaction.CanSelect || interaction.IsObserving)
		{
			if (sensor.enabled) Hide();
			return;
		}

		// The existing interior camera is at seated eye height, even with floor tracking.
		Quaternion inverse = Quaternion.Inverse(headset.centerEyeRotation.ReadValue());
		Vector3 offset = controller.devicePosition.ReadValue() - headset.centerEyePosition.ReadValue();
		transform.SetLocalPositionAndRotation(inverse * offset, inverse * controller.deviceRotation.ReadValue());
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

		if (nearest != null && nearest.TryGrip(this))
			gripUp = controller.deviceRotation.ReadValue() * Vector3.up;
	}

	internal Vector2 ReadTilt()
	{
		// Express the original up axis in the controller's current frame, independent of HMD motion.
		Vector3 up = Quaternion.Inverse(controller.deviceRotation.ReadValue()) * gripUp;
		// Measure each tilt independently so leaning past vertical cannot reverse the other axis.
		float roll = Mathf.Asin(Mathf.Clamp(-up.x, -1f, 1f));
		float pitch = Mathf.Asin(Mathf.Clamp(up.z, -1f, 1f));
		return new Vector2(roll, pitch) * Mathf.Rad2Deg;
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
		if (grip != null) grip.action?.Disable();
		Hide();
	}
}
