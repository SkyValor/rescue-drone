namespace RescueDrone;

using Chickensoft.Introspection;
using Chickensoft.LogicBlocks;
using Godot;

public partial class EnemyAILogic
{
    public partial record State
    {
        /// <summary>
        /// The enemy drone maintains this position while looking at the player drone.
        /// If the player drone moves away beyond an ideal distance, we jump to the
        /// <see cref="State.Pursuit"/> state.
        /// </summary>
        [Meta]
        public partial record Stay : Chase
        {
            public Stay()
            {
                OnAttach(() => DebugConsole.Print("OnAttach state Stay"));
                this.OnEnter(() => Output(new Output.VelocityComputed(Vector3.Zero)));
            }
            
            public override Transition On(in Input.PhysicsTick input)
            {
                base.On(input);
                
                var enemy = Get<EnemyAIDrone>();
                var settings = Get<EnemyDroneSettings>();
                var playerPosition = Get<Data>().LastPlayerSvoNode.Position;
                var toPlayer = enemy.GlobalPosition.DirectionTo(playerPosition) with { Y = 0f };

                if (PlayerNotInIdealDistance(Get<Data>(), Get<EnemyDroneSettings>()))
                    return To<Pursuit>();
                
                ComputeSmoothRotation(enemy, toPlayer, settings.TurnSpeed, (float) input.Delta);
                return ToSelf();
            }

            private static bool PlayerNotInIdealDistance(Data data, EnemyDroneSettings settings)
            {
                var enemySvoPosition = data.EnemySvoNode.Position;
                var playerSvoPosition = data.LastPlayerSvoNode.Position;
                var distanceToPlayer = enemySvoPosition.DistanceTo(playerSvoPosition);
                return distanceToPlayer < settings.MinDistance || distanceToPlayer > settings.MaxDistance;
            }

        }
    }
}
