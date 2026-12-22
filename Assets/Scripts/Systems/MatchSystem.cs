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

        // Quick local check: is this tile part of a line of 3 or more, or of a 2x2 square?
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
            if (vertical >= 3) return true;

            for (int dx = -1; dx <= 1; dx += 2)
                for (int dy = -1; dy <= 1; dy += 2)
                    if (board.GetTile(pos.x + dx, pos.y) == type && board.GetTile(pos.x, pos.y + dy) == type && board.GetTile(pos.x + dx, pos.y + dy) == type) return true;

            return false;
        }

        // Tiles of one colour that go together: lines and squares that touch are one group
        private class Group
        {
            public HashSet<Vector2Int> slots = new HashSet<Vector2Int>();
            public int longestLine;
            public bool horizontal;
            public bool vertical;
            public bool square;

            public void Join(Group other)
            {
                slots.UnionWith(other.slots);
                longestLine = Mathf.Max(longestLine, other.longestLine);
                horizontal |= other.horizontal;
                vertical |= other.vertical;
                square |= other.square;
            }

            // The power-up this shape makes, the strongest first
            public TileType PowerUp()
            {
                if (longestLine >= 5) return TileType.ColorBomb;
                if (horizontal && vertical) return TileType.TNT; // L, T or cross

                // As in Candy Crush and Royal Match, the rocket points across the match:
                // four in a row make a rocket that clears a column, four in a column one that clears a row
                if (longestLine == 4) return horizontal ? TileType.RocketVertical : TileType.RocketHorizontal;

                return square ? TileType.Propeller : TileType.None;
            }
        }

        public MatchResult FindMatches(Vector2Int swapPosA, Vector2Int swapPosB)
        {
            MatchResult result = new MatchResult();
            List<Group> matchGroups = new List<Group>();

            //for finding horizontal matches
            for (int y = 0; y < board.Height; y++)
            {
                for (int x = 0; x < board.Width - 2; x++)
                {
                    TileType current = board.GetTile(x, y);
                    if (!IsBaseColor(current)) continue;

                    if (board.GetTile(x + 1, y) == current && board.GetTile(x + 2, y) == current)
                    {
                        HashSet<Vector2Int> slots = new HashSet<Vector2Int> {
                            new Vector2Int(x, y), new Vector2Int(x + 1, y), new Vector2Int(x + 2, y)
                        };

                        // 3'ten fazla var mı diye sağa doğru kontrol et
                        int nextX = x + 3;
                        while (nextX < board.Width && board.GetTile(nextX, y) == current)
                        {
                            slots.Add(new Vector2Int(nextX, y));
                            nextX++;
                        }
                        matchGroups.Add(new Group { slots = slots, longestLine = slots.Count, horizontal = true });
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
                        HashSet<Vector2Int> slots = new HashSet<Vector2Int> {
                            new Vector2Int(x, y), new Vector2Int(x, y + 1), new Vector2Int(x, y + 2)
                        };

                        int nextY = y + 3;
                        while (nextY < board.Height && board.GetTile(x, nextY) == current)
                        {
                            slots.Add(new Vector2Int(x, nextY));
                            nextY++;
                        }
                        matchGroups.Add(new Group { slots = slots, longestLine = slots.Count, vertical = true });
                        y = nextY - 1;
                    }
                }
            }

            //for finding 2x2 squares
            for (int x = 0; x < board.Width - 1; x++)
            {
                for (int y = 0; y < board.Height - 1; y++)
                {
                    TileType current = board.GetTile(x, y);
                    if (!IsBaseColor(current)) continue;
                    if (board.GetTile(x + 1, y) != current || board.GetTile(x, y + 1) != current || board.GetTile(x + 1, y + 1) != current) continue;

                    HashSet<Vector2Int> slots = new HashSet<Vector2Int> {
                        new Vector2Int(x, y), new Vector2Int(x + 1, y), new Vector2Int(x, y + 1), new Vector2Int(x + 1, y + 1)
                    };
                    matchGroups.Add(new Group { slots = slots, square = true });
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
                        if (matchGroups[i].slots.Overlaps(matchGroups[j].slots))
                        {
                            matchGroups[i].Join(matchGroups[j]);
                            matchGroups.RemoveAt(j);
                            merged = true;
                            break;
                        }
                    }
                    if (merged) break;
                }
            } while (merged);

            //every group is destroyed, and some shapes leave a power-up behind
            foreach (Group shape in matchGroups)
            {
                HashSet<Vector2Int> group = shape.slots;
                result.matchedTiles.UnionWith(group);

                TileType specialType = shape.PowerUp();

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