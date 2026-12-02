using Match3Engine.Systems;

namespace Match3Engine.Commands
{
    // Lets everything fall, slide and spawn until the board is full again
    public class RefillCommand : ICommand
    {
        private GravitySystem gravitySystem;
        private SpawnSystem spawnSystem;

        public RefillCommand(GravitySystem gravity, SpawnSystem spawner)
        {
            gravitySystem = gravity;
            spawnSystem = spawner;
        }

        public void Execute()
        {
            gravitySystem.Refill(spawnSystem);
        }
    }
}
