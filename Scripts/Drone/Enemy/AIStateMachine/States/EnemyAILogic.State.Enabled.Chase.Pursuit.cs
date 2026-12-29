namespace RescueDrone;

using System.Collections.Generic;
using System.Linq;
using Chickensoft.Introspection;
using Godot;

public partial class EnemyAILogic
{
    public partial record State
    {
        /// <summary>
        /// The enemy drone closes in on the player drone. This is done by getting an ideal target position,
        /// set between an acceptable range of distance, and generating a pathway to that position.
        ///
        /// This state responds to inputs of the player drone being too close, in which it changes to <see cref="State.Retreat"/>,
        /// and being close enough, in which it changes to <see cref="State.Stay"/>.
        /// The first is useful to avoid cases in which the player drone is way too close to the enemy and hinder its sight sensor and weapons.
        /// </summary>
        [Meta]
        public partial record Pursuit : Chase, IGet<Input.TriggerRam>, IGet<Input.Moved>
        {
            private readonly Color DebugMinDistanceColor = new(Colors.AntiqueWhite, 0.02f);
            private readonly Color DebugMaxDistanceColor = new(Colors.DarkGoldenrod, 0.045f);
            private readonly Color DebugIdealTargetColor = new(Colors.DeepPink, 0.01f);
            private readonly Color DebugPathEndColor = new(Colors.Purple, 0.4f);
            private Vector3? DebugIdealTarget;
            
            private readonly float[] PitchAngles = [ Mathf.DegToRad(0f), Mathf.DegToRad(35f), Mathf.DegToRad(-35f) ];
            private readonly float[] YawAngles = // TODO: Check if more angles are not necessary !!
            [
                Mathf.DegToRad(25f), Mathf.DegToRad(-25f),
                Mathf.DegToRad(50f), Mathf.DegToRad(-50f),
                Mathf.DegToRad(80f), Mathf.DegToRad(-80f)
            ];
            
            private readonly float[] CenterAngles =
            [
                Mathf.DegToRad(0f), Mathf.DegToRad(45f), Mathf.DegToRad(90f), Mathf.DegToRad(135f),
                Mathf.DegToRad(180f), Mathf.DegToRad(225f), Mathf.DegToRad(270f), Mathf.DegToRad(315f)
            ];

            private Vector3 idealTarget;
            
            private Vector3 previousPlayerPosition;
            private Vector3 estimatedPlayerVelocity;
            private bool hasPlayerSample;
            
            public Pursuit()
            {
                OnAttach(() =>
                {
                    DebugConsole.Print("OnAttach state Pursuit");
                    estimatedPlayerVelocity = Vector3.Zero;
                    hasPlayerSample = false;
                });
            }

            // public override Transition On(in Input.PhysicsTick input)
            // {
            //     base.On(input);
            //
            //     var data = Get<Data>();
            //     var enemy = Get<EnemyAIDrone>();
            //     var player = Get<IGameRepo>().PlayerDrone.Value;
            //     var settings = Get<EnemyDroneSettings>();
            //
            //     DebugDraw();
            //
            //     var enemySvoPosition = data.EnemySvoNode.Position;
            //     var playerSvoPosition = data.LastPlayerSvoNode.Position;
            //     
            //     var toPlayer = playerSvoPosition - enemySvoPosition;
            //     var toPlayerHorizontal = toPlayer with { Y = 0f };
            //     if (PlayerInStackingDistance(toPlayerHorizontal.Length(), settings.StackingDistance))
            //         return To<Ramming>();
            //     
            //     if (PathwayIsEmpty(data.SvoPath) || PlayerPassedThreshold(player, data, settings))
            //     {
            //         var idealTarget = GetIdealTarget(enemySvoPosition, playerSvoPosition, toPlayerHorizontal);
            //         RequestRepath(idealTarget, enemy, player);
            //     }
            //     if (PathwayIsEmpty(data.SvoPath))
            //     {
            //         // Cannot proceed as there is no path to follow
            //         return ToSelf();
            //     }
            //
            //     ComputeVelocity(input.Delta, settings.MaxSpeed, false);
            //     ComputeSmoothRotation(enemy, toPlayerHorizontal, settings.TurnSpeed, (float) input.Delta);
            //     return ToSelf();
            // }

            private void SetupTheIdealTargetPosition()
            {
                if (SetTargetByLineOfSight()) return;
                if (SetTargetBySurroundCandidates()) return;
            }
            
            private bool SetTargetByLineOfSight()
            {
                var playerSvoNode = Get<Data>().LastPlayerSvoNode;
                var enemySvoNode = Get<Data>().EnemySvoNode;

                var toEnemy = playerSvoNode.Position.DirectionTo(enemySvoNode.Position);
                var candidatePosition = playerSvoNode.Position + toEnemy * Get<EnemyDroneSettings>().SweetSpot;

                var svo = Get<IGameRepo>().SVO.Value;
                var candidateSvoNode = svo.GetNodeAtPositionPrecise(candidatePosition);
                if (candidateSvoNode is null || candidateSvoNode.IsOccupied) return false;
                
                if (!IsPathClear(enemySvoNode.Position, candidateSvoNode.Position)) return false;
                if (!IsPathClear(candidateSvoNode.Position, playerSvoNode.Position)) return false;

                idealTarget = candidateSvoNode.Position;
                return true;
            }

            private bool SetTargetBySurroundCandidates()
            {
                var player = Get<Data>().PlayerDrone;
                var enemy = Get<EnemyAIDrone>();

                var candidates = GetSurroundCandidates();
                
                // Set path
                var idealCandidate = candidates[0];
                Get<Data>().SvoPath = idealCandidate.Key;
                Get<Data>().CurrentPathIndex = idealCandidate.Key.Length == 1 ? 0 : 1;
            }

            private List<KeyValuePair<Vector3[], float>> GetSurroundCandidates()
            {
                var playerSvoNode = Get<Data>().LastPlayerSvoNode;
                var enemySvoNode = Get<Data>().EnemySvoNode;
                var candidates = new List<KeyValuePair<Vector3[], float>>();

                foreach (var centerAngle in CenterAngles)
                {
                    var direction = Vector3.Forward.Rotated(Vector3.Up, centerAngle);
                    var candidate = GetCandidatePoint(playerSvoNode.Position, direction);
                    if (candidate is null) continue;

                    var candidatePosition = (Vector3) candidate;
                    var path = GeneratePathway(enemySvoNode.Position, candidatePosition);
                    if (path is null) continue;

                    candidates.Add(new KeyValuePair<Vector3[], float>(path, PathDistanceSquared(path)));
                }

                candidates = candidates.OrderByDescending(pair => pair.Value).ToList();
                return candidates;
            }

            private static float PathDistanceSquared(Vector3[] path)
            {
                var distance = 0f;
                if (path.Length <= 1) return distance;

                for (int i = 0; i < path.Length - 1; i++)
                {
                    distance += path[i].DistanceSquaredTo(path[i + 1]);
                }

                return distance;
            }

            private Vector3? GetCandidatePoint(Vector3 origin, Vector3 direction)
            {
                var settings = Get<EnemyDroneSettings>();
                var target = origin + direction * settings.SweetSpot;
                var query = new PhysicsRayQueryParameters3D
                {
                    From = origin,
                    To = target,
                    CollisionMask = (1 << 4 - 1) | (1 << 8 - 1), // Buildings are set in layer 4. Invisible boundaries in 8.
                    Exclude = [Get<Data>().PlayerDrone.GetRid()]
                };

                var result = Get<World3D>().DirectSpaceState.IntersectRay(query);
                if (result.Count == 0) return target;
                
                // In case of collision, check if distance is greater than MinDistance.
                var collisionPosition = result["position"].AsVector3();
                if (origin.DistanceTo(collisionPosition) >= settings.MinDistance) return target;

                return null;
            }

            private bool IsPathClear(Vector3 start, Vector3 end)
            {
                return Get<IPathfindSVO>().IsPathClear(start, end, Get<World3D>(), Get<EnemyAIDrone>().DroneRadius, [Get<EnemyAIDrone>().GetRid()]);
            }
            
            public override Transition On(in Input.PhysicsTick input)
            {
                base.On(input);
                var data = Get<Data>();

                // We do nothing in the first frame; we will have an estimate in the next one
                if (!hasPlayerSample)
                {
                    previousPlayerPosition = data.PlayerDrone.GlobalPosition;
                    hasPlayerSample = true;
                    return ToSelf();
                }

                var enemy = Get<EnemyAIDrone>();
                var settings = Get<EnemyDroneSettings>();
                var deltaTime = (float) input.Delta;
                
                var playerPosition = data.PlayerDrone.GlobalPosition;
                var moveDirection = GetPursuitDesiredDirection(playerPosition, enemy, deltaTime);
                if (moveDirection == Vector3.Zero)
                    return To<Stay>();
                
                var targetSpeed = GetTargetSpeed(data, settings); // TODO: Technically this should be data.CurrentMaxSpeed
                var desiredVelocity = moveDirection * targetSpeed;
                var velocity = enemy.Velocity;
                var speedBleedingFactor = GetSpeedBleedingFactor(velocity, desiredVelocity, settings);
                velocity = velocity.Lerp(desiredVelocity, speedBleedingFactor * deltaTime);
                Output(new Output.VelocityComputed(velocity));

                if (moveDirection != Vector3.Zero)
                    ComputeSmoothRotation(enemy, moveDirection, settings.TurnSpeed, deltaTime);

                return ToSelf();
            }

            private static float GetSpeedBleedingFactor(Vector3 velocity, Vector3 desiredVelocity, 
                EnemyDroneSettings settings)
            {
                return velocity.LengthSquared() < desiredVelocity.LengthSquared()
                    ? settings.Acceleration
                    : settings.Deceleration;
            }

            private static float GetTargetSpeed(Data data, EnemyDroneSettings settings)
            {
                var distanceToPlayer = data.EnemySvoNode.Position.DistanceTo(data.LastPlayerSvoNode.Position);
                
                // Scale speed slightly by how far past MaxDistance the player is
                var excessDistance = Mathf.Max(0f, distanceToPlayer - settings.MaxDistance);
                var pursuitSpeedFactor = Mathf.Clamp(0.75f + excessDistance / settings.MaxDistance * 0.25f, 0.75f, 1f);
                return settings.MaxSpeed * pursuitSpeedFactor;
            }

            #region Pursuit Helper
            private static bool PlayerInStackingDistance(float horizontalDistance, float stackingDistance)
            {
                return horizontalDistance <= stackingDistance;
            }
            
            private static bool PathwayIsEmpty(Vector3[] pathway)
            {
                return pathway is null || pathway.Length == 0;
            }
            
            private static bool PlayerPassedThreshold(PlayerDrone player, Data data, EnemyDroneSettings settings)
            {
                var playerPosition = player.GlobalPosition;
                return playerPosition.DistanceTo(data.LastRepathPosition) >= settings.RepathThreshold;
            }
            
            /// <summary>
            /// Calculate and return the ideal position in world space where the enemy drone should be relative to
            /// the player drone. The ideal target will only take in consideration the horizontal distance (XZ-axis)
            /// between enemy and player and strive for a sweet spot between minimum distance and maximum distance.
            ///
            /// The returned value will also have in consideration to have a height (Y-axis) that is eye-level to
            /// the player drone.
            /// </summary>
            private Vector3 GetIdealTarget(Vector3 enemySvoPosition, Vector3 playerSvoPosition, Vector3 toPlayerHorizontal)
            {
                var settings = Get<EnemyDroneSettings>();
                var directionToPlayer = toPlayerHorizontal.Normalized();
                
                var idealTarget = playerSvoPosition - directionToPlayer * settings.SweetSpot;
                idealTarget = ApplyPreferredHeightOffset(idealTarget, enemySvoPosition, playerSvoPosition,
                    settings.PreferredHeightOffset);

                DebugIdealTarget = idealTarget;
                return idealTarget;
            }

            private void RequestRepath(Vector3 idealTarget, EnemyAIDrone enemy, PlayerDrone player)
            {
                var path = GeneratePathway(enemy.GlobalPosition, idealTarget);
                if (path.Length == 0)
                {
                    DebugConsole.PrintError("Error in state Pursuit. Generated path is empty.");
                    return;
                }
                if (path.Length == 1)
                {
                    DebugConsole.Print("Path has one point. We are currently on the spot.");
                    return;
                }
                
                var data = Get<Data>();
                data.SvoPath = path;
                data.CurrentPathIndex = path.Length == 1 ? 0 : 1;
                data.LastRepathPosition = player.GlobalPosition;
            }
            
            public Transition On(in Input.TriggerRam input)
            {
                return To<Ramming>();
            }
            #endregion

            private Vector3 GetPursuitDesiredDirection(Vector3 playerPosition, EnemyAIDrone enemy, float deltaTime)
            {
                UpdatePlayerVelocityEstimate(playerPosition, deltaTime);
                var settings = Get<EnemyDroneSettings>();
                var pursuitTarget = GetPursuitTarget(playerPosition, enemy, settings);
                
                var pursuitTargetVoxel = GetVoxelNode(pursuitTarget);
                if (pursuitTargetVoxel is null || pursuitTargetVoxel.IsOccupied)
                {
         
                }

                if (Get<Data>().EnemySvoNode == pursuitTargetVoxel)
                    return Vector3.Zero;
                
                var enemySvoNode = Get<Data>().EnemySvoNode;
                var minNodeSize = Get<IGameRepo>().SVO.Value.MinNodeSize;
                var toTargetDirection = DirectionToTarget(pursuitTargetVoxel, enemySvoNode, minNodeSize);

                return toTargetDirection == Vector3.Zero 
                    ? Vector3.Zero // We are on the target voxel node
                    : ResolvePursuitEvasion(enemy, settings, toTargetDirection); // Check for potential collision and evade if blocked
            }
            
            private void UpdatePlayerVelocityEstimate(Vector3 playerPosition, float deltaTime)
            {
                if (deltaTime > 0f) 
                    estimatedPlayerVelocity = (playerPosition - previousPlayerPosition) / deltaTime;

                previousPlayerPosition = playerPosition;
            }

            private Vector3 GetPursuitTarget(Vector3 playerPosition, EnemyAIDrone enemy, EnemyDroneSettings settings)
            {
                var pursuitTarget = GetTargetFromPlayerRelative(playerPosition, enemy, settings);
                if (IsPursuitTargetValid(pursuitTarget)) return pursuitTarget;
                
                pursuitTarget = GetTargetFromPlayerToEnemy(playerPosition, pursuitTarget, settings);
                if (IsPursuitTargetValid(pursuitTarget)) return pursuitTarget;
                
                pursuitTarget = GetTargetFromPlayerBack(playerPosition, settings);
                if (IsPursuitTargetValid(pursuitTarget)) return pursuitTarget;

                // Return current position when pursuit is not currently possible.
                return enemy.GlobalPosition;
            }

            private Vector3 GetTargetFromPlayerRelative(Vector3 playerPosition, EnemyAIDrone enemy, 
                EnemyDroneSettings settings)
            {
                var expectedPlayerPosition = playerPosition + estimatedPlayerVelocity * settings.PredictionTime;
                var toEnemyDirection = (enemy.GlobalPosition - playerPosition).Normalized();
                return expectedPlayerPosition + toEnemyDirection * settings.SweetSpot;
            }

            private static Vector3 GetTargetFromPlayerToEnemy(Vector3 playerPosition, Vector3 enemyPosition, EnemyDroneSettings settings)
            {
                var toEnemy = (enemyPosition - playerPosition).Normalized();
                return playerPosition + toEnemy * settings.SweetSpot;
            }

            private Vector3 GetTargetFromPlayerBack(Vector3 playerPosition, EnemyDroneSettings settings)
            {
                var backDirection = estimatedPlayerVelocity.Inverse().Normalized();
                return playerPosition + backDirection * settings.SweetSpot;
            }

            private bool IsPursuitTargetValid(Vector3 pursuitTarget)
            {
                var voxel = GetVoxelNode(pursuitTarget);
                return voxel is not null && voxel.IsEmpty;
            }

            private VoxelNode GetVoxelNode(Vector3 pursuitTarget)
            {
                var svo = Get<IGameRepo>().SVO.Value;
                return svo.GetNodeAtPositionPrecise(pursuitTarget);
            }

            private static Vector3 DirectionToTarget(VoxelNode pursuitTarget, VoxelNode enemySvoNode, float minNodeSize)
            {
                var pursuitSvoPosition = pursuitTarget.Position;
                var enemySvoPosition = enemySvoNode.Position;
                var toPursuitTarget = pursuitSvoPosition - enemySvoPosition;
                return toPursuitTarget.Length() >= minNodeSize
                    ? toPursuitTarget.Normalized()
                    : Vector3.Zero;
            }

            private Vector3 ResolvePursuitEvasion(EnemyAIDrone enemy, EnemyDroneSettings settings, 
                Vector3 targetDirection)
            {
                var enemyPosition = enemy.GlobalPosition;
                var probeEnd = enemyPosition + targetDirection * settings.EvasionLookAhead;
                if (IsPursuitSegmentClear(enemyPosition, probeEnd, enemy.DroneRadius))
                    return targetDirection;
                
                // Candidate yaw/pitch angles to steer around obstacles while keeping pursuit momentum
                var bestEvadeDirection = Vector3.Zero;
                var bestScore = -999f;

                foreach (var pitch in PitchAngles)
                {
                    var pitchAxis = targetDirection.Cross(Vector3.Up);
                    if (pitchAxis.LengthSquared() < 0.001f)
                        pitchAxis = enemy.Basis.X;
                    
                    pitchAxis = pitchAxis.Normalized();

                    foreach (var yaw in YawAngles)
                    {
                        var candidate = targetDirection
                            .Rotated(Vector3.Up, yaw)
                            .Rotated(pitchAxis, pitch)
                            .Normalized();
                        
                        var candidateEnd = enemyPosition + candidate * settings.EvasionLookAhead;
                        if (!IsPursuitSegmentClear(enemyPosition, candidateEnd, enemy.DroneRadius))
                            continue;
                        
                        // Favor directions aligned with both desired mimic travel and approaching the target
                        var score = candidate.Dot(targetDirection) + 0.5f * candidate.Dot(targetDirection); // TODO: Same thing written twice
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestEvadeDirection = candidate;
                        }
                    }
                }
                
                if (bestEvadeDirection != Vector3.Zero)
                    return bestEvadeDirection;
                
                // Last-resort vertical step if horizontal/angled lanes are blocked
                if (IsPursuitSegmentClear(enemyPosition, enemyPosition + Vector3.Up * settings.EvasionLookAhead, enemy.DroneRadius))
                    return Vector3.Up;

                if (IsPursuitSegmentClear(enemyPosition, enemyPosition + Vector3.Down * settings.EvasionLookAhead, enemy.DroneRadius))
                    return Vector3.Down;

                return Vector3.Zero;
            }

            private bool IsPursuitSegmentClear(Vector3 start, Vector3 end, float radius)
            {
                // Fast SVO check first
                var svo = Get<IGameRepo>().SVO.Value;
                if (svo is not null)
                {
                    var leaf = svo.GetNodeAtPositionPrecise(end);
                    if (leaf is null || leaf.IsOccupied) return false;
                }
                
                // Accurate physics sphere cast for complex StaticBody3D geometry
                var spaceState = Get<World3D>().DirectSpaceState;
                if (spaceState is null) return true;

                var query = new PhysicsShapeQueryParameters3D();
                var sphere = new SphereShape3D { Radius = radius };
                query.Shape = sphere;
                query.Transform = new Transform3D(Basis.Identity, start);
                query.CollisionMask = (1 << 4 - 1) | (1 << 8 - 1);
                query.Motion = end - start;

                var result = spaceState.CastMotion(query);
                var safeFraction = result[0];
                return safeFraction >= 1f;
            }
            
            private Vector3 CalculateDynamicPursuitTarget()
            {
                var data = Get<Data>();
                var enemySvoPosition = data.EnemySvoNode.Position;
                var playerSvoPosition = data.LastPlayerSvoNode.Position;

                var toPlayer = playerSvoPosition - enemySvoPosition;
                var toPlayerXZ = toPlayer with { Y = 0f };
                // var horizontalDistance = toPlayerXZ.Length();
                // if (horizontalDistance < 1.5f)
                // {
                //     // If the enemy is directly above or below the player,
                //     // add a horizontal offset to force it to step out of the side
                //     var sideStep = new Vector3(-toPlayer.Z, 0f, toPlayer.X).Normalized();
                //     if (sideStep == Vector3.Zero) sideStep = Vector3.Forward;
                // }

                var settings = Get<EnemyDroneSettings>();
                var distanceSweetSpot = (settings.MinDistance + settings.MaxDistance) * 0.5f;
                // var distanceToPlayer = toPlayerXZ.Length();

                // // The target speed increases as the player gets farther away from the 'sweet spot' and closer to MaxDistance.
                // // Overshooting MaxDistance keeps the target speed at MaxSpeed.
                // var percentage = Utils.PercentageCalculate(distanceSweetSpot, settings.MaxDistance, distanceToPlayer);
                // percentage = Mathf.Clamp(percentage, 0f, 1f);
                // var targetSpeed = Mathf.Lerp(0f, settings.MaxSpeed, percentage);

                var directionToPlayer = toPlayerXZ.Normalized();
                var idealTarget = playerSvoPosition - directionToPlayer * distanceSweetSpot;
                idealTarget = ApplyPreferredHeightOffset(idealTarget, enemySvoPosition, playerSvoPosition, settings.PreferredHeightOffset);
                DebugIdealTarget = idealTarget;
                return idealTarget;
            }
            
            private static Vector3 ApplyPreferredHeightOffset(Vector3 idealTarget, Vector3 enemyPosition,
                Vector3 playerPosition, float heightOffset)
            {
                if (enemyPosition.Y > playerPosition.Y)
                    idealTarget.Y = playerPosition.Y + heightOffset;
                if (enemyPosition.Y < playerPosition.Y)
                    idealTarget.Y = playerPosition.Y - heightOffset;

                return idealTarget;
            }
            
            private void TravelToSweetSpot(EnemyAIDrone enemy, PlayerDrone player, EnemyDroneSettings settings, double delta)
            {
                var enemyPosition = enemy.GlobalPosition;
                var playerPosition = player.GlobalPosition;
                
                // Calculate how far off from our sweet spot we currently are
                var distanceToPlayer = enemyPosition.DistanceTo(playerPosition);
                var distanceToSweetSpot = (settings.MinDistance + settings.MaxDistance) * 0.5f;
                var maxErrorRange = (settings.MaxDistance - settings.MinDistance) * 0.5f;

                // Intensity factor: 0.0 when right at the sweet spot, 1.0 when hitting Min or Max bounds
                var errorAmount = Mathf.Abs(distanceToPlayer - distanceToSweetSpot);
                var intensity = Mathf.Clamp(errorAmount / maxErrorRange, 0f, 1f);

                // Scale acceleration speed proportionally:
                // The further out of bounds it is, the faster it reacts!
                var targetSpeed = Mathf.Lerp(settings.MaxSpeed * 0.3f, settings.MaxSpeed, intensity);

                // Move the enemy drone towards the ideal target, but keep looking at the player
                var toPlayer = (playerPosition - enemy.GlobalPosition) with { Y = 0f };

                ComputeVelocity(delta, targetSpeed, false, onFinalTargetReached: () => Input(new Input.PlayerDroneCloseEnough()));
                ComputeSmoothRotation(enemy, toPlayer, settings.TurnSpeed, (float) delta);
            }

            /// <summary>
            /// From this drone's perspective, calculate the ideal target position to move to in order to be
            /// in an acceptable range of distance to the player.
            /// </summary>
            /// <param name="enemy"></param>
            /// <param name="player"></param>
            /// <param name="settings"></param>
            /// <returns></returns>
            private static Vector3 CalculatePursuitTarget(EnemyAIDrone enemy, PlayerDrone player,
                EnemyDroneSettings settings)
            {
                // var enemyPosition = enemy.GlobalPosition;
                // var playerPosition = player.GlobalPosition;
                //
                // var toPlayer = playerPosition - enemyPosition;
                // var distance = toPlayer.Length();

                // If the drone is outside the player range, accelerate to have higher speed and
                // aim for the center of range

                // If the drone is inside the player range and player is traveling away (distance increasing),
                // accelerate slightly towards it

                // If the drone is inside the player range and player is traveling towards us
                // (distance decreasing), back away slightly

                var toEnemy = enemy.GlobalPosition - player.GlobalPosition;
                var currentDistance = toEnemy.Length();

                if (currentDistance < 0.1f)
                {
                    return player.GlobalPosition + new Vector3(0f, 0f, settings.MinDistance);
                }

                var directionFromPlayer = toEnemy.Normalized();
                var targetDistance = Mathf.Clamp(currentDistance, settings.MinDistance, settings.MaxDistance);
                return player.GlobalPosition + directionFromPlayer * targetDistance;

                // var playerPosition = player.GlobalPosition;
                // var toPlayer = playerPosition - enemy.GlobalPosition;
                // var distance = toPlayer.Length();
                // var targetDistance = Mathf.Clamp(distance, settings.MinDistance, settings.MaxDistance);
                // return playerPosition - toPlayer.Normalized() * targetDistance;
            }

            public Transition On(in Input.Moved input)
            {
                // Check if the enemy drone is at the end of the path
                var data = Get<Data>();
                var stoppingSpeed = Get<EnemyDroneSettings>().StoppingSpeed;
                var enemyVelocity = Get<EnemyAIDrone>().Velocity;
                var isEndOfPath = data.CurrentPathIndex == data.SvoPath.Length - 1;
                
                if (isEndOfPath && enemyVelocity.Length() <= stoppingSpeed)
                    return To<Stay>();

                return ToSelf();
            }

            #region Debug Drawing

            private void DebugDraw()
            {
                var data = Get<Data>();
                var settings = Get<EnemyDroneSettings>();
                var enemyPosition = Get<EnemyAIDrone>().GlobalPosition;
                
                DrawMinMaxDistance(enemyPosition, settings.MinDistance, settings.MaxDistance);
                DrawIdealTarget();
                DrawPathEnd(data);
            }
            
            private void DrawMinMaxDistance(Vector3 position, float minDistance, float maxDistance)
            {
                DebugDraw3D.DrawCylinderAb(
                    a: position + Vector3.Down * 0.25f,
                    b: position + Vector3.Up * 0.25f,
                    radius: minDistance,
                    color: DebugMinDistanceColor);
                DebugDraw3D.DrawCylinderAb(
                    a: position + Vector3.Down * 0.1f,
                    b: position + Vector3.Up * 0.1f,
                    radius: maxDistance,
                    color: DebugMaxDistanceColor);
            }

            private void DrawIdealTarget()
            {
                if (DebugIdealTarget is null) return; 
                DebugDraw3D.DrawSphere((Vector3) DebugIdealTarget, color: DebugIdealTargetColor);
            }

            private void DrawPathEnd(Data data)
            {
                if (data.SvoPath is null || data.SvoPath.Length == 0) return;
                DebugDraw3D.DrawSphere(data.SvoPath[^1], color: DebugPathEndColor);
            }
            
            #endregion
            
        }
    }
}
