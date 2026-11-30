namespace RescueDrone;

using Chickensoft.AutoInject;
using Chickensoft.Introspection;
using Chickensoft.Sync.Primitives;
using Godot;

[Meta(typeof(IAutoNode))]
public partial class EnemyAIDrone : CharacterBody3D, IFlyingDrone, IProvide<IDroneRepo>
{
	public override void _Notification(int what) => this.Notify(what);
	
	[Export] public bool StartInPatrol { get; set; }
	[Export] public bool StayInPatrol { get; set; }
	
	[Export(PropertyHint.ResourceType, "EnemyDroneSettings")]
	public EnemyDroneSettings Settings { get; private set; } = new();

	[Dependency] private IGameRepo GameRepo => this.DependOn<IGameRepo>();

	[Node] private CollisionShape3D Collider { get; set; }
	[Node] private SightSensorCone3D SightSensor { get; set; }
	[Node] private ProximitySensor ProximitySensor { get; set; }
	[Node] private Area3D RamAreaCollider { get; set; }
	
	#region AI State Machine
	private EnemyAILogic AIStateMachine { get; set; }
	private EnemyAILogic.IBinding AIStateBinding { get; set; }
	#endregion
	
	private DroneRepo DroneRepo { get; set; }
	IDroneRepo IProvide<IDroneRepo>.Value() => DroneRepo;

	private AutoValue<SparseVoxelOctree>.Binding octreeBind;
	
	public float DroneRadius => Collider.Shape is not SphereShape3D sphereShape ? 0f : sphereShape.Radius;

	public void OnEnterTree()
	{
		RamAreaCollider.BodyEntered += OnRamCollision;
		
		SetPhysicsProcess(false);
	}

	public void OnResolved()
	{
		var octree = GameRepo.SVO.Value;
		if (octree is null)
		{
			octreeBind = GameRepo.SVO.Bind();
			octreeBind.OnValue(StartAIStateMachine);
		}
		else
		{
			StartAIStateMachine(octree);
		}
	}
	
	public void OnExitTree()
	{
		RamAreaCollider.BodyEntered -= OnRamCollision;
		
		AIStateBinding.Dispose();
	}

	public void OnPhysicsProcess(double delta)
	{
		AIStateMachine.Input(new EnemyAILogic.Input.PhysicsTick(delta));

		MoveAndSlide();
		AIStateMachine.Input(new EnemyAILogic.Input.Moved());

		// Get collision information. If there is a collision, send to LogicBlock by Input.
		var collision = GetLastSlideCollision();
		if (collision is null) return;
	}

	private void StartAIStateMachine(SparseVoxelOctree octree)
	{
		if (octree is null) return;

		octreeBind?.Dispose();

		AIStateMachine = new EnemyAILogic();
		AIStateMachine.Set(new EnemyAILogic.Data());
		AIStateMachine.Set(new VoxelOctreeAStar(octree) as IPathfindSVO);
		AIStateMachine.Set(ProximitySensor);
		AIStateMachine.Set(GetWorld3D());
		AIStateMachine.Set(SightSensor);
		AIStateMachine.Set(GameRepo);
		AIStateMachine.Set(Settings);
		AIStateMachine.Set(this);
		
		AIStateBinding = AIStateMachine.Bind();
		AIStateBinding
			.Handle((in EnemyAILogic.Output.RotationComputed output) => GlobalTransform = output.GlobalTransform)
			.Handle((in EnemyAILogic.Output.VelocityComputed output) => Velocity = output.Velocity)
			.Handle((in EnemyAILogic.Output.EnableRamCollision output) =>
			{
				var playerDrone = GameRepo.PlayerDrone.Value;
				if (playerDrone is null) return;

				RamAreaCollider.Monitoring = output.IsEnabled;
				if (output.IsEnabled)
					AddCollisionExceptionWith(playerDrone);
				else
					RemoveCollisionExceptionWith(playerDrone);
			})
			.When<EnemyAILogic.State.Ramming>(_ => { });
		
		AIStateMachine.Start();
		SetPhysicsProcess(true);
	}

	private void OnRamCollision(Node3D other)
	{
		if (other is PlayerDrone)
		{
			// TODO:
			// We rammed against player.
			// Send ram force to player drone.
			// Play impact VFX and SFX.
			
			AIStateMachine?.Input(new EnemyAILogic.Input.RammedIntoPlayer());
		}
	}

}
