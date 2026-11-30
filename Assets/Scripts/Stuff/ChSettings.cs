using Assets.Scripts.Core;
using Assets.Scripts.Map;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

[CreateAssetMenu]
public class ChSettings : ScriptableObject
{
	[SerializeField, Range(0f, 50f)]
	public float maxSpeed = 5f;

	[SerializeField, Range(0f, 5f)]
	public float maxAcceleration = 0.3f;

    [SerializeField, Range(0f, 50f)]
    public float maxSpeedFloat = 7f;

    [SerializeField, Range(0f, 5f)]
    public float maxAccelerationFloat = 0.1f;

    [SerializeField, Range(0f, 10f)]
	public float jumpHeight = 1.2f;

    [SerializeField, Range(0f, 50f), Tooltip("Rychlost x ve vzduchu při řízeném skoku (AI). 0 = jako maxSpeed.")]
    public float maxSpeedAir = 0f;

    public float MaxSpeedAir => maxSpeedAir > 0 ? maxSpeedAir : maxSpeed;

	public float LegTimeout = 5 * 1.3f;

	public float LegForce = 1.5f;
	public float LegForceDampening = 0.3f;
	public float LegSideLimit = 3;
	public float DragCoef = 1f;
	public float ArmInForceCoef = 2f;

	[Tooltip("Nejstrmější svah, který ještě bere jako zem [°].")]
	public float maxGroundAngle = 40f;
	public float minGroundDotProduct { get; private set; }

	public int armCatchLayerMask { get; private set; }
	public int legStandLayerMask { get; private set; }

	// Vychozi rezim pohybu pro druh. ChLegsArms ho smi za behu prepnout (MoveMode).
	public MovementMode DefaultMovementMode = MovementMode.Legged;

	[NonSerialized]
	private bool initialized;
	[NonSerialized]
	private Vector2Int armCellRadius;
	public float[] limbZ { get; private set; }   // z koncetin vuci ArmSphere

	public Vector2 HoldPosition;
	public Ksid HoldType;
	public float HoldMoveSpeed = 1f;
	public float HoldMoveAcceleration = 0.2f;

	[Tooltip("Kde se objeví výkal, vůči ArmSphere. x je ve směru natočení postavy (jako HoldPosition).")]
	public Vector2 WastePosition;

	[Tooltip("Max. rychlost hodu [m/s] - platí pro lehké předměty.")]
	public float ThrowMaxSpeed = 11f;
	[Tooltip("Síla hodu: těžší předměty letí nejvýš ThrowPower/√m [m/s] (omezená energie hodu, m·v² ≤ ThrowPower²).")]
	public float ThrowPower = 20f;

	public float MaxThrowSpeed(float mass) => Mathf.Min(ThrowMaxSpeed, ThrowPower / Mathf.Sqrt(mass));

	[Tooltip("Materiál colliderů těla za bdění (NoFriction). Ve spánku se vymění za SleepMaterial. Prázdné = bez výměny.")]
	public PhysicsMaterial AwakeMaterial;
	[Tooltip("Materiál colliderů těla ve spánku - s třením, ať spící tělo neklouže (frictionCombine ne Minimum).")]
	public PhysicsMaterial SleepMaterial;

	public void Initialize(SphereCollider ArmSphere, Transform[] Limbs)
	{
		if (!initialized)
		{
			initialized = true;
			limbZ = Limbs.Select(l => l.position.z - ArmSphere.transform.position.z).ToArray();
			armCatchLayerMask = LayerMask.GetMask("Default", "Catches", "SmallObjs", "MovingObjs");
			legStandLayerMask = LayerMask.GetMask("Default", "Catches", "MovingObjs");
			armCellRadius.x = Mathf.CeilToInt(ArmSphere.radius * Map.CellSize2dInv.x);
			armCellRadius.y = Mathf.CeilToInt(ArmSphere.radius * Map.CellSize2dInv.y);
			minGroundDotProduct = Mathf.Cos(maxGroundAngle * Mathf.Deg2Rad);
		}
	}

	public Vector2Int ArmCellRadius => armCellRadius;
}
