using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.Systems
{
    public class SpawnSystem
    {
        private BoardModel board;
        private TileType[] availableTypes;

        // A seeded generator, so the same seed always produces the same tiles
        private System.Random random;

        private List<TileType> candidates = new List<TileType>();

        public SpawnSystem(BoardModel boardModel, TileType[] types, System.Random seededRandom)
        {
            // Hooking up my board and the tile types allowed in this level
            board = boardModel;
            availableTypes = types;
            random = seededRandom;
        }

        // Puts a random tile from the level's colours into one slot, and says which it was
        public TileType SpawnAt(int x, int y)
        {
            TileType randomType = availableTypes[random.Next(availableTypes.Length)];
            board.SetTile(x, y, randomType);
            return randomType;
        }

        // Deals random tiles over the whole board, never completing three in a row or four in a square.
        // Used for the starting board so the level does not begin with free matches.
        // Crates and holes already on the board are left where they are.
        public void FillWithoutMatches()
        {
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    TileType current = board.GetTile(x, y);
                    if (TileTypes.IsObstacle(current)) continue;

                    candidates.Clear();

                    foreach (TileType type in availableTypes)
                    {
                        bool completesRow = board.GetTile(x - 1, y) == type && board.GetTile(x - 2, y) == type;
                        bool completesColumn = board.GetTile(x, y - 1) == type && board.GetTile(x, y - 2) == type;

                        bool completesSquare = board.GetTile(x - 1, y) == type && board.GetTile(x, y - 1) == type && board.GetTile(x - 1, y - 1) == type;

                        if (!completesRow && !completesColumn && !completesSquare) candidates.Add(type);
                    }

                    // With only one or two colours there may be no safe choice, so I take any
                    TileType chosen = candidates.Count > 0
                        ? candidates[random.Next(candidates.Count)]
                        : availableTypes[random.Next(availableTypes.Length)];

                    board.SetTile(x, y, chosen);
                }
            }
        }
    }
}
