using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.Systems
{
    public class MatchResult
    {
        public HashSet<Vector2Int> matchedTiles = new HashSet<Vector2Int>();
        public Dictionary<Vector2Int, TileType> specialsToCreate = new Dictionary<Vector2Int, TileType>();

        // The power-ups that went off, in order; a match has none
        public List<Blast> blasts = new List<Blast>();

        // How many separate blasts reached a slot. A strong crate loses a layer for each.
        public Dictionary<Vector2Int, int> hits = new Dictionary<Vector2Int, int>();

        public int HitsOn(Vector2Int slot)
        {
            int count;
            return hits.TryGetValue(slot, out count) ? count : 1;
        }
    }

    public class MatchSystem
    {
        private BoardModel board;

        public MatchSystem(BoardModel boardModel)
        {
            board = boardModel;
        }

        private bool IsBaseColor(TileType type)
        {
            return type >= TileType.Red && type <= TileType.Pink;
        }

        // Quick local check: is this tile part of a line of 3 or more?
        public bool HasMatchAt(Vector2Int pos)
        {
            TileType type = board.GetTile(pos.x, pos.y);
            if (!IsBaseColor(type)) return false;

            int horizontal = 1;
            for (int x = pos.x - 1; board.GetTile(x, pos.y) == type; x--) horizontal++;
            for (int x = pos.x + 1; board.GetTile(x, pos.y) == type; x++) horizontal++;
            if (horizontal >= 3) return true;

            int vertical = 1;
            for (int y = pos.y - 1; board.GetTile(pos.x, y) == type; y--) vertical++;
            for (int y = pos.y + 1; board.GetTile(pos.x, y) == type; y++) vertical++;
            return vertical >= 3;
        }

        public MatchResult FindMatches(Vector2Int swapPosA, Vector2Int swapPosB)
        {
            MatchResult result = new MatchResult();
            List<HashSet<Vector2Int>> matchGroups = new List<HashSet<Vector2Int>>();

            //for finding horizontal matches
            for (int y = 0; y < board.Height; y++)
            {
                for (int x = 0; x < board.Width - 2; x++)
                {
                    TileType current = board.GetTile(x, y);
                    if (!IsBaseColor(current)) continue;

                    if (board.GetTile(x + 1, y) == current && board.GetTile(x + 2, y) == current)
                    {
                        HashSet<Vector2Int> group = new HashSet<Vector2Int> {
                            new Vector2Int(x, y), new Vector2Int(x + 1, y), new Vector2Int(x + 2, y)
                        };

                        // 3'ten fazla var mı diye sağa doğru kontrol et
                        int nextX = x + 3;
                        while (nextX < board.Width && board.GetTile(nextX, y) == current)
                        {
                            group.Add(new Vector2Int(nextX, y));
                            nextX++;
                        }
                        matchGroups.Add(group);
                        x = nextX - 1;
                    }
                }
            }

            //for finding vertical matches
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height - 2; y++)
                {
                    TileType current = board.GetTile(x, y);
                    if (!IsBaseColor(current)) continue;

                    if (board.GetTile(x, y + 1) == current && board.GetTile(x, y + 2) == current)
                    {
                        HashSet<Vector2Int> group = new HashSet<Vector2Int> {
                            new Vector2Int(x, y), new Vector2Int(x, y + 1), new Vector2Int(x, y + 2)
                        };

                        int nextY = y + 3;
                        while (nextY < board.Height && board.GetTile(x, nextY) == current)
                        {
                            group.Add(new Vector2Int(x, nextY));
                            nextY++;
                        }
                        matchGroups.Add(group);
                        y = nextY - 1;
                    }
                }
            }

            //merge the finalized groups
            bool merged;
            do
            {
                merged = false;
                for (int i = 0; i < matchGroups.Count; i++)
                {
                    for (int j = i + 1; j < matchGroups.Count; j++)
                    {
                        if (matchGroups[i].Overlaps(matchGroups[j]))
                        {
                            matchGroups[i].UnionWith(matchGroups[j]);
                            matchGroups.RemoveAt(j);
                            merged = true;
                            break;
                        }
                    }
                    if (merged) break;
                }
            } while (merged);

            //analyze the groups and determine the special groups (L and T)
            foreach (var group in matchGroups)
            {
                result.matchedTiles.UnionWith(group);

                int minX = group.Min(p => p.x);
                int maxX = group.Max(p => p.x);
                int minY = group.Min(p => p.y);
                int maxY = group.Max(p => p.y);

                int width = maxX - minX + 1;
                int height = maxY - minY + 1;
                int count = group.Count;

                TileType specialType = TileType.None;

                //merge rules
                if (count >= 5)
                {
                    if (width >= 5 || height >= 5) specialType = TileType.ColorBomb; // 5 union for color bomb
                    else specialType = TileType.TNT; // L or T union (in 3x3 area)
                }
                else if (count == 4)
                {
                    // As in Candy Crush and Royal Match, the rocket points across the match:
                    // four in a row make a rocket that clears a column, four in a column one that clears a row
                    if (width == 4) specialType = TileType.RocketVertical;
                    else if (height == 4) specialType = TileType.RocketHorizontal;
                }

                if (specialType != TileType.None)
                {
                    /* We create the special tile where the player touched.
                     * If the match is in cascade situtation the special tile will create on most intersection point.
                     */
                    Vector2Int spawnPos = group.First();
                    if (group.Contains(swapPosA)) spawnPos = swapPosA;
                    else if (group.Contains(swapPosB)) spawnPos = swapPosB;
                    else
                    {
                        int maxNeighbors = -1;
                        foreach (var p in group)
                        {
                            int neighbors = 0;
                            if (group.Contains(new Vector2Int(p.x + 1, p.y))) neighbors++;
                            if (group.Contains(new Vector2Int(p.x - 1, p.y))) neighbors++;
                            if (group.Contains(new Vector2Int(p.x, p.y + 1))) neighbors++;
                            if (group.Contains(new Vector2Int(p.x, p.y - 1))) neighbors++;

                            if (neighbors > maxNeighbors)
                            {
                                maxNeighbors = neighbors;
                                spawnPos = p;
                            }
                        }
                    }
                    result.specialsToCreate[spawnPos] = specialType;
                }
            }

            AddAdjacentCrates(result);
            return result;
        }

        private static readonly Vector2Int[] neighbours =
        {
            Vector2Int.left, Vector2Int.right, Vector2Int.up, Vector2Int.down
        };

        // A match also breaks every crate and stone standing right next to it
        private void AddAdjacentCrates(MatchResult result)
        {
            List<Vector2Int> crates = null;

            foreach (Vector2Int pos in result.matchedTiles)
            {
                foreach (Vector2Int direction in neighbours)
                {
                    Vector2Int beside = pos + direction;

                    if (TileTypes.BreaksNextToMatch(board.GetTile(beside.x, beside.y)))
                    {
                        if (crates == null) crates = new List<Vector2Int>();
                        crates.Add(beside);
                    }
                }
            }

            if (crates != null) result.matchedTiles.UnionWith(crates);
        }
    }
}