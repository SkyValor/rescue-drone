namespace RescueDrone;

using Chickensoft.Introspection;
using Godot;

public partial class EnemyAILogic
{
    [Meta, Id("enemy_ai_logic_data")]
    public partial record Data
    {
        // public float CurrentTargetSpeed { get; set; }
        
        public float CurrentMaxSpeed { get; set; }
        
        public float CurrentAcceleration { get; set; }
        
        public float CurrentDashSpeed { get; set; }
        
        /// <summary>
        /// The point pathway that the enemy drone is using in order to travel in 3D space.
        /// </summary>
        public Vector3[] SvoPath { get; set; }
        
        /// <summary>
        /// The current index to get the corresponding target point from the SVO pathway.
        /// </summary>
        public int CurrentPathIndex { get; set; }
        
        /// <summary>
        /// Current circuit that the enemy drone is circulating in order to scan around.
        /// </summary>
        public WaypointCircuit CurrentCircuit { get; set; }
        
        /// <summary>
        /// Target waypoint that the enemy drone is traveling to or currently at.
        /// </summary>
        public Waypoint CurrentWaypoint { get; set; }
        
        /// <summary>
        /// Whether the player drone is currently being detected by the enemy drone. If set to false,
        /// the player is considered hidden or too far away.
        /// </summary>
        public bool PlayerDetected { get; set; }
        
        public PlayerDrone PlayerDrone { get; set; }
        
        /// <summary>
        /// The player's last known position in the A* graph. This relates to the sparse voxel octree
        /// and to which voxel node the player was currently sitting on.
        /// </summary>
        public VoxelNode LastPlayerSvoNode { get; set; }
        
        /// <summary>
        /// The enemy drone's current position in the A* graph. This relates to the sparse voxel octree
        /// and to which voxel node the enemy is currently sitting on.
        /// </summary>
        public VoxelNode EnemySvoNode { get; set; }
        
        /// <summary>
        /// The player drone's position (in global space) when the drone recalculated the SVO
        /// pathway most recently.
        /// </summary>
        public Vector3 LastRepathPosition { get; set; }
        
        /// <summary>
        /// The target number of scans the drone will perform during scanning phase.
        /// </summary>
        public int TargetNumberOfScans { get; set; }
        
        /// <summary>
        /// How many times has the enemy drone performed the scanning feature.
        /// </summary>
        public int CurrentScanCount { get; set; }
        
        /// <summary>
        /// The target duration the drone will be holding the scanning phase for.
        /// </summary>
        public float ScanDuration { get; set; }
        
        /// <summary>
        /// Time elapsed since the start of this instance of scan.
        /// </summary>
        public float CurrentScanTime { get; set; }
        
        /// <summary>
        /// The direction for the enemy drone to look at when scanning for the player drone.
        /// </summary>
        public Vector3 ScanDirection { get; set; }
        
        /// <summary>
        /// Whether the drone is currently holding a gaze during scanning phase.
        /// </summary>
        public bool IsScanning { get; set; }
        
        public Vector3 RamDirection { get; set; }
    }
}
