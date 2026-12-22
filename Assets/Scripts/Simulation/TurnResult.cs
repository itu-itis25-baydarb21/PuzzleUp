using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Core;
using Match3Engine.Systems;

namespace Match3Engine.Simulation
{
    // A tile at a slot, with the type it had or was given
    public struct PlacedTile
    {
        public Vector2Int position;
        public TileType type;

        public PlacedTile(Vector2Int pos, TileType tileType)
        {
            position = pos;
            type = tileType;
        }
    }

    // One round of destroy -> fall -> refill. A turn has one of these per cascade.
    public class CascadeStep
    {
        // Power-ups that fired this step: the player's own first, then those it set off, in order.
        // Only the first step of a move has these.
        public List<Blast> activated = new List<Blast>();

        // What was destroyed, with the type each tile had
        public List<PlacedTile> destroyed = new List<PlacedTile>();

        // Power-ups created in place of a destroyed tile
        public List<PlacedTile> specials = new List<PlacedTile>();

        // Strong crates that were hit but not broken, with the weaker crate they became
        public List<PlacedTile> damaged = new List<PlacedTile>();

        // Slots whose ice broke
        public List<Vector2Int> iceBroken = new List<Vector2Int>();

        // Chains that broke; the tiles they held stay where they are
        public List<Vector2Int> chainsBroken = new List<Vector2Int>();

        // How the board filled up again, in order: tiles falling or sliding, and new tiles arriving.
        // A tile can appear in several events, for example spawned and then slid diagonally.
        public List<RefillEvent> refill = new List<RefillEvent>();
    }

    // Everything that happened in one move. The simulation has already applied all of it;
    // the view replays it step by step so it can be animated.
    public class TurnResult
    {
        // False when the swap was rejected. Nothing changed and no move was spent.
        public bool valid;

        public List<CascadeStep> steps = new List<CascadeStep>();

        // True when the board ran out of moves afterwards and was shuffled
        public bool shuffled;
    }
}
