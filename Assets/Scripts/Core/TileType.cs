namespace Match3Engine.Core
{
    public enum TileType
    {
        None,
        Red,
        Blue,
        Green,
        Yellow,
        Purple,
        Pink,

        RocketHorizontal,
        RocketVertical,
        TNT,
        ColorBomb,

        // Obstacles. New values go at the end so saved levels and scenes keep their numbers.

        // Cannot be swapped or matched. Falls like a tile, and breaks when a match
        // is made next to it or an explosion reaches it.
        Crate,

        // A slot that is not part of the board. Never holds a tile; tiles fall straight past it.
        Hole,

        // Crates that need more than one hit. Each hit turns them into the next weaker crate:
        // Crate3 -> Crate2 -> Crate -> gone. Only a crate that breaks completely counts for a goal.
        Crate2,
        Crate3,

        // A layer under a tile rather than a tile. It never moves, and breaks when the tile on top
        // of it is destroyed. Used in LevelObstacle and LevelGoal; never placed in the grid itself.
        Ice,

        // A block that never moves and that nothing falls through. Tiles slide in diagonally to
        // fill the slots under it. Breaks like a crate: a match next to it, or an explosion over it.
        Stone,

        // A lock over a tile. The tile cannot be swapped and does not fall, but it can be part of
        // a match; a match or explosion that includes it breaks the chain and leaves the tile.
        // Used in LevelObstacle; never placed in the grid itself.
        Chain,

        // A power-up made by four in a square. Breaks the tiles around it and flies off to one more.
        Propeller
    }

    public static class TileTypes
    {
        public static bool IsPowerUp(TileType type)
        {
            return (type >= TileType.RocketHorizontal && type <= TileType.ColorBomb) || type == TileType.Propeller;
        }

        public static bool IsCrate(TileType type)
        {
            return type == TileType.Crate || type == TileType.Crate2 || type == TileType.Crate3;
        }

        // Things in the grid that keep their slot through shuffles and new deals
        public static bool IsObstacle(TileType type)
        {
            return IsCrate(type) || type == TileType.Hole || type == TileType.Stone;
        }

        // Things a match next to them can break
        public static bool BreaksNextToMatch(TileType type)
        {
            return IsCrate(type) || type == TileType.Stone;
        }

        // What a crate becomes after one hit. A one-hit crate becomes None: it is gone.
        public static TileType Weakened(TileType crate)
        {
            if (crate == TileType.Crate3) return TileType.Crate2;
            if (crate == TileType.Crate2) return TileType.Crate;
            return TileType.None;
        }
    }
}
