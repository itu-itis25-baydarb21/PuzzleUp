using System.Collections.Generic;
using UnityEngine;

namespace Match3Engine.Simulation
{
    // A move as it is shown to a player who has been looking for one: drag this tile that way,
    // and these come together
    public class MoveHint
    {
        public Vector2Int from;
        public Vector2Int to;

        // Every tile taking part, where it stands before the move
        public List<Vector2Int> tiles = new List<Vector2Int>();
    }
}
