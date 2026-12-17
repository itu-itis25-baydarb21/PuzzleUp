using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.Systems
{
    // A single tile falling from one slot to another
    public struct TileMove
    {
        public Vector2Int from;
        public Vector2Int to;

        public TileMove(Vector2Int fromPos, Vector2Int toPos)
        {
            from = fromPos;
            to = toPos;
        }
    }

    // One thing that happened while the board refilled: a tile moved, or a new one arrived
    public struct RefillEvent
    {
        // True for a new tile entering the board at `to`; false for a tile moving from `from` to `to`
        public bool spawned;
        public Vector2Int from;
        public Vector2Int to;

        // The new tile's type, for spawns
        public TileType type;

        public static RefillEvent Move(Vector2Int from, Vector2Int to)
        {
            return new RefillEvent { spawned = false, from = from, to = to };
        }

        public static RefillEvent Spawn(Vector2Int at, TileType type)
        {
            return new RefillEvent { spawned = true, from = at, to = at, type = type };
        }
    }

    public class GravitySystem
    {
        private BoardModel board;

        // Every fall from my last vertical pass, in the order it happened
        public List<TileMove> LastMoves { get; private set; } = new List<TileMove>();

        // Everything that happened in my last full refill, in order, so the view can replay it
        public List<RefillEvent> LastRefill { get; private set; } = new List<RefillEvent>();

        public GravitySystem(BoardModel boardModel)
        {
            // I need the board reference to move tiles downwards
            board = boardModel;
        }

        // Stone and chained tiles never move, and nothing falls through them
        public bool IsFixed(int x, int y)
        {
            return board.GetTile(x, y) == TileType.Stone || board.HasChain(x, y);
        }

        // A tile that gravity is allowed to move
        private bool CanFall(int x, int y)
        {
            TileType type = board.GetTile(x, y);
            return type != TileType.None && type != TileType.Hole && !IsFixed(x, y);
        }

        // Only the straight-down part: every tile falls as far as it can in its own column
        public void ApplyGravity()
        {
            LastMoves.Clear();
            FallStraightDown();
        }

        // The whole refill, as in Candy Crush: tiles fall straight down, new tiles enter from the
        // top of every column that is open to the top, and a gap that nothing can reach from above
        // (because a stone or a chained tile sits over it) is filled by a tile sliding in diagonally.
        // That repeats until nothing more can move.
        public void Refill(SpawnSystem spawner)
        {
            LastMoves.Clear();
            LastRefill.Clear();

            // Every pass either fills a gap or moves a tile lower, so this always ends;
            // the cap only guards against a mistake turning that into a hang
            for (int pass = 0; pass < 10000; pass++)
            {
                bool changed = FallStraightDown();
                changed |= SpawnFromTop(spawner);

                // Diagonal slides only once straight falls and new tiles have done all they can
                if (changed) continue;
                if (!SlideOneDiagonally()) break;
            }
        }

        private bool FallStraightDown()
        {
            bool moved = false;

            // I'm going through each column from bottom to top
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    if (board.GetTile(x, y) != TileType.None) continue;

                    // Found an empty spot, let's find the first tile above it to pull down
                    for (int aboveY = y + 1; aboveY < board.Height; aboveY++)
                    {
                        TileType tileAbove = board.GetTile(x, aboveY);

                        // A hole is not part of the board, so I look straight past it
                        if (tileAbove == TileType.Hole) continue;

                        // A stone or a chained tile holds up everything above it
                        if (IsFixed(x, aboveY)) break;

                        if (tileAbove != TileType.None)
                        {
                            // Move the tile down and clear its old spot
                            Vector2Int from = new Vector2Int(x, aboveY);
                            Vector2Int to = new Vector2Int(x, y);
                            board.SetTile(x, y, tileAbove);
                            board.SetTile(x, aboveY, TileType.None);
                            LastMoves.Add(new TileMove(from, to));
                            LastRefill.Add(RefillEvent.Move(from, to));
                            moved = true;
                            break;
                        }
                    }
                }
            }

            return moved;
        }

        // New tiles fill the empty slots that have nothing above them but more empty slots and holes
        private bool SpawnFromTop(SpawnSystem spawner)
        {
            bool spawned = false;

            for (int x = 0; x < board.Width; x++)
            {
                // Lowest first, so the tiles stack in the order they will land
                int lowestOpen = board.Height;
                for (int y = board.Height - 1; y >= 0; y--)
                {
                    TileType type = board.GetTile(x, y);
                    if (type == TileType.Hole) continue;
                    if (type != TileType.None || IsFixed(x, y)) break;
                    lowestOpen = y;
                }

                for (int y = lowestOpen; y < board.Height; y++)
                {
                    if (board.GetTile(x, y) != TileType.None) continue;

                    TileType type = spawner.SpawnAt(x, y);
                    LastRefill.Add(RefillEvent.Spawn(new Vector2Int(x, y), type));
                    spawned = true;
                }
            }

            return spawned;
        }

        // Fills one stranded gap from a neighbouring column, preferring the left. Returns false if
        // no gap can be filled this way.
        private bool SlideOneDiagonally()
        {
            for (int y = 0; y < board.Height; y++)
            {
                for (int x = 0; x < board.Width; x++)
                {
                    if (board.GetTile(x, y) != TileType.None) continue;

                    for (int side = -1; side <= 1; side += 2)
                    {
                        int fromX = x + side;
                        int fromY = y + 1;
                        if (!CanFall(fromX, fromY)) continue;

                        Vector2Int from = new Vector2Int(fromX, fromY);
                        Vector2Int to = new Vector2Int(x, y);
                        board.SetTile(x, y, board.GetTile(fromX, fromY));
                        board.SetTile(fromX, fromY, TileType.None);
                        LastRefill.Add(RefillEvent.Move(from, to));
                        return true;
                    }
                }
            }

            return false;
        }
    }
}
