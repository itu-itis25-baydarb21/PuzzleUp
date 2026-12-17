using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.Systems
{
    // A swap between two neighbouring slots. When both slots are the same, it is a tap:
    // a power-up fired where it stands.
    public struct Move
    {
        public Vector2Int a;
        public Vector2Int b;

        public Move(Vector2Int posA, Vector2Int posB)
        {
            a = posA;
            b = posB;
        }
    }

    // Decides which swaps are allowed. The game and the bots both ask this, so they always agree.
    public class MoveFinder
    {
        private BoardModel board;
        private MatchSystem matchSystem;
        private PowerUpSystem powerUpSystem;

        public MoveFinder(BoardModel boardModel, MatchSystem matches, PowerUpSystem powerUps)
        {
            board = boardModel;
            matchSystem = matches;
            powerUpSystem = powerUps;
        }

        // A swap is valid when the two slots are neighbours and swapping them either
        // triggers a power-up or puts one of the two tiles into a line of 3.
        // A tap (the same slot twice) is valid on a power-up, which then fires on its own.
        public bool IsValidMove(Vector2Int a, Vector2Int b)
        {
            if (!board.IsValidPosition(a.x, a.y) || !board.IsValidPosition(b.x, b.y)) return false;

            // A chained tile is locked in place: it can be matched into, but never moved or tapped
            if (board.HasChain(a.x, a.y) || board.HasChain(b.x, b.y)) return false;

            if (a == b) return powerUpSystem.IsPowerUp(board.GetTile(a.x, a.y));
            if (Mathf.Abs(a.x - b.x) + Mathf.Abs(a.y - b.y) != 1) return false;

            TileType typeA = board.GetTile(a.x, a.y);
            TileType typeB = board.GetTile(b.x, b.y);

            if (!CanBeSwapped(typeA) || !CanBeSwapped(typeB)) return false;
            if (powerUpSystem.IsPowerUp(typeA) || powerUpSystem.IsPowerUp(typeB)) return true;
            if (typeA == typeB) return false;

            // Trying the swap on my data grid, checking, then putting it back
            board.SetTile(a.x, a.y, typeB);
            board.SetTile(b.x, b.y, typeA);

            bool createsMatch = matchSystem.HasMatchAt(a) || matchSystem.HasMatchAt(b);

            board.SetTile(a.x, a.y, typeA);
            board.SetTile(b.x, b.y, typeB);

            return createsMatch;
        }

        // Colours and power-ups can be swapped. Empty slots, crates and holes cannot.
        private static bool CanBeSwapped(TileType type)
        {
            return type != TileType.None && !TileTypes.IsObstacle(type);
        }

        // Every valid swap on the board, each listed once
        public List<Move> FindValidMoves()
        {
            List<Move> moves = new List<Move>();

            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    Vector2Int pos = new Vector2Int(x, y);
                    Vector2Int right = new Vector2Int(x + 1, y);
                    Vector2Int up = new Vector2Int(x, y + 1);

                    if (IsValidMove(pos, pos)) moves.Add(new Move(pos, pos));
                    if (IsValidMove(pos, right)) moves.Add(new Move(pos, right));
                    if (IsValidMove(pos, up)) moves.Add(new Move(pos, up));
                }
            }

            return moves;
        }

        public bool HasValidMove()
        {
            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    Vector2Int pos = new Vector2Int(x, y);

                    if (IsValidMove(pos, new Vector2Int(x + 1, y))) return true;
                    if (IsValidMove(pos, new Vector2Int(x, y + 1))) return true;
                }
            }

            return false;
        }
    }
}
