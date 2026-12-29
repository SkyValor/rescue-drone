namespace RescueDrone;

using Chickensoft.Introspection;
using Godot;

public partial class EnemyAILogic
{
    public partial record State
    {
        [Meta]
        public partial record Chase : Enabled, IGet<Input.PlayerLost>
        {
            private Vector3 lastPlayerPosition;
            private Vector3 calculatedPlayerVelocity;
            
            public override Transition On(in Input.PhysicsTick input)
            {
                base.On(input);
                DrawPlayerDetectionLine(true);
                return ToSelf();
            }

            public Transition On(in Input.PlayerLost input) => To<Fetch>();

            public Vector3 GetAggressiveTarget(float deltaTime)
            {
                var settings = Get<EnemyDroneSettings>();
                var player = Get<IGameRepo>().PlayerDrone.Value;
                var playerPosition = player.GlobalPosition;

                calculatedPlayerVelocity = (playerPosition - lastPlayerPosition) / deltaTime;
                lastPlayerPosition = playerPosition;

                var enemy = Get<EnemyAIDrone>();
                var enemyPosition = enemy.GlobalPosition;
                var currentDistanceToPlayer = enemyPosition.DistanceTo(playerPosition);
                var playerSpeed = calculatedPlayerVelocity.Length();

                // --- Priority 1: INTERCEPTION (Cutting Off Fly-Bys) ---
                // If player is moving too fast and heading generally toward or across our sector
                if (playerSpeed > 3f)
                {
                    var toEnemy = (enemyPosition - playerPosition).Normalized();
                    var closingDot = calculatedPlayerVelocity.Normalized().Dot(toEnemy);
                    
                    // If the player's trajectory brings them close to us, cut them off!
                    if (closingDot > -0.2f) // Not flying directly away
                    {
                        // Predict where the player will be in the near future and
                        // target slightly ahead of their path
                        return playerPosition + calculatedPlayerVelocity * settings.InterceptionPredictionTime;
                    }
                }
                
                // --- Priority 2: RAMMING / IMPACT ATTACK (Stacking Distance) ---
                // If the player is too close or trying to close in, ram them!
                if (currentDistanceToPlayer < settings.RamTriggerDistance)
                {
                    // If we are below the player, charge up into them.
                    // Otherwise, dive-bomb down.
                    var ramTarget = playerPosition;
                    
                    if (enemyPosition.Y < playerPosition.Y) 
                        ramTarget.Y -= 0.5f;
                    else 
                        ramTarget.Y += 0.5f;

                    return ramTarget;
                }
                
                // --- Priority 3: SWEET SPOT PURSUIT (Default Spacing) ---
                // Player is maintaining distance of fleeing. Fall back to the sweet spot orbit.
                var sweetSpot = (settings.MinDistance + settings.MaxDistance) * 0.5f;
                var toPlayer = playerPosition - enemyPosition;

                var horizontalToPlayer = toPlayer with { Y = 0f };
                if (horizontalToPlayer.Length() < 1.5f)
                {
                    
                }

                var toPlayerDirection = toPlayer.Normalized();
                var idealTarget = playerPosition - toPlayerDirection * sweetSpot;
                return idealTarget with { Y = playerPosition.Y + 2f }; // Hover slightly above eye level
            }
            
            // We can only ascend/descend if the horizontal distance to the player is greater than
            // the stacking distance.
            
            
            // If horizontal distance is less than the stacking distance
            
            // 1. We have to move in the opposite direction of its movement.
            
            // 2. If we are above/bellow the player (more than preferred height),
            // then we move towards the preferred height.
            
            // If we are to Retreat (move away from the player), check if the movement is valid (check collisions)
            // If we are ascending/descending, take that into consideration as well. If the ascension/descension
            // is not possible, simply move away from the player until it is.
            
        }
    }
}
