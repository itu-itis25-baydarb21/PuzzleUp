using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.Systems
{
    // What an explosion covers
    public enum BlastShape
    {
        // One power-up on its own
        Row,
        Column,
        Square,
        Colour,

        // Two swapped into each other
        Cross,            // rocket + rocket: the row and the column
        WideCross,        // rocket + TNT: three rows and three columns
        BigSquare,        // TNT + TNT
        ColourToPowerUps, // colour ball + rocket or TNT: a whole colour turns into that power-up and fires
        Board             // colour ball + colour ball
    }

    // One power-up going off
    public class Blast
    {
        public Vector2Int position;
        public TileType type;
        public BlastShape shape;

        // Fired by a colour ball it was swapped with, or turned into by it, rather than by the player or a chain
        public bool fromBall;

        // Every slot it reaches, its own first
        public List<Vector2Int> slots;
    }

    // Decides what my special tiles destroy: on their own, combined, and by setting each other off.
    public class PowerUpSystem
    {
        // Slots reached on each side of the centre
        private const int tntRadius = 1;
        private const int bigTntRadius = 3;

        private BoardModel board;
        private int[] countPerType = new int[System.Enum.GetValues(typeof(TileType)).Length];

        public PowerUpSystem(BoardModel boardModel)
        {
            board = boardModel;
        }

        public bool IsPowerUp(TileType type)
        {
            return type == TileType.RocketHorizontal || type == TileType.RocketVertical ||
                   type == TileType.TNT || type == TileType.ColorBomb;
        }

        // Fires the power-ups at the two slots of a move that was already made on the board. The same slot
        // twice is a tap. Every power-up an explosion reaches goes off too, and so on until none is left.
        public MatchResult Explode(Vector2Int a, Vector2Int b)
        {
            MatchResult result = new MatchResult();
            HashSet<Vector2Int> fired = new HashSet<Vector2Int> { a, b };

            TileType typeA = board.GetTile(a.x, a.y);
            TileType typeB = board.GetTile(b.x, b.y);
            bool powerUpA = IsPowerUp(typeA);
            bool powerUpB = IsPowerUp(typeB);

            // On its own, a colour ball takes the colour there is most of; swapped, the colour it met
            if (a == b) Fire(result, a, typeA, ShapeOf(typeA), MostCommonColour(null));
            else if (powerUpA && powerUpB) Combine(result, a, b, typeA, typeB, fired);
            else if (powerUpA) Fire(result, a, typeA, ShapeOf(typeA), typeB);
            else Fire(result, b, typeB, ShapeOf(typeB), typeA);

            // The list grows while I walk it: that is the chain reaction
            for (int i = 0; i < result.blasts.Count; i++)
            {
                foreach (Vector2Int slot in result.blasts[i].slots)
                {
                    TileType type = board.GetTile(slot.x, slot.y);

                    // Under a chain only the chain breaks, so the power-up is still there afterwards
                    if (!IsPowerUp(type) || board.HasChain(slot.x, slot.y) || !fired.Add(slot)) continue;

                    Fire(result, slot, type, ShapeOf(type), type == TileType.ColorBomb ? MostCommonColour(result.matchedTiles) : TileType.None);
                }
            }

            return result;
        }

        // Two power-ups swapped into each other make one bigger explosion, where the player dropped the first
        private void Combine(MatchResult result, Vector2Int a, Vector2Int b, TileType typeA, TileType typeB, HashSet<Vector2Int> fired)
        {
            bool ballA = typeA == TileType.ColorBomb;
            bool ballB = typeB == TileType.ColorBomb;
            bool tntA = typeA == TileType.TNT;
            bool tntB = typeB == TileType.TNT;

            if (ballA && ballB) Fire(result, b, TileType.ColorBomb, BlastShape.Board, TileType.None);
            else if (ballA) TurnColourInto(result, a, b, typeB, fired);
            else if (ballB) TurnColourInto(result, b, a, typeA, fired);
            else if (tntA && tntB) Fire(result, b, TileType.TNT, BlastShape.BigSquare, TileType.None);
            else if (tntA || tntB) Fire(result, b, TileType.TNT, BlastShape.WideCross, TileType.None);
            else Fire(result, b, typeB, BlastShape.Cross, TileType.None);
        }

        // Every tile of the most common colour becomes the power-up the ball was swapped with, and all of them
        // fire. The board itself is not changed: a turned tile still counts for its colour's goal.
        private void TurnColourInto(MatchResult result, Vector2Int ball, Vector2Int partner, TileType powerUp, HashSet<Vector2Int> fired)
        {
            TileType colour = MostCommonColour(null);
            List<Vector2Int> turned = new List<Vector2Int>();
            List<Vector2Int> onlyHit = new List<Vector2Int> { ball };

            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    if (colour == TileType.None || board.GetTile(x, y) != colour) continue;

                    // A chained tile cannot turn; the ball just breaks its chain
                    (board.HasChain(x, y) ? onlyHit : turned).Add(new Vector2Int(x, y));
                }
            }

            // Nearest first, so the volley spreads out from the ball. Ties need an order too, or the same
            // seed could play out differently.
            turned.Sort((p, q) =>
            {
                int byDistance = (p - ball).sqrMagnitude.CompareTo((q - ball).sqrMagnitude);
                if (byDistance != 0) return byDistance;
                return p.x != q.x ? p.x.CompareTo(q.x) : p.y.CompareTo(q.y);
            });

            Add(result, new Blast { position = ball, type = TileType.ColorBomb, shape = BlastShape.ColourToPowerUps, slots = onlyHit });
            Fire(result, partner, powerUp, ShapeOf(powerUp), TileType.None, true);

            foreach (Vector2Int slot in turned)
            {
                TileType type = powerUp;

                // Rockets point both ways, in a checkerboard rather than at random, so that a bot looking
                // at the move sees exactly what playing it does
                if (type != TileType.TNT) type = (slot.x + slot.y) % 2 == 0 ? TileType.RocketHorizontal : TileType.RocketVertical;

                fired.Add(slot);
                Fire(result, slot, type, ShapeOf(type), TileType.None, true);
            }
        }

        private void Fire(MatchResult result, Vector2Int position, TileType type, BlastShape shape, TileType colour, bool fromBall = false)
        {
            Add(result, new Blast { position = position, type = type, shape = shape, slots = Area(position, shape, colour), fromBall = fromBall });
        }

        private static void Add(MatchResult result, Blast blast)
        {
            result.blasts.Add(blast);

            foreach (Vector2Int slot in blast.slots)
            {
                result.matchedTiles.Add(slot);

                int hits;
                result.hits.TryGetValue(slot, out hits);
                result.hits[slot] = hits + 1;
            }
        }

        private static BlastShape ShapeOf(TileType type)
        {
            switch (type)
            {
                case TileType.RocketHorizontal: return BlastShape.Row;
                case TileType.RocketVertical: return BlastShape.Column;
                case TileType.TNT: return BlastShape.Square;
                default: return BlastShape.Colour;
            }
        }

        // Every slot one power-up destroys on its own
        public HashSet<Vector2Int> GetExplosionArea(Vector2Int pos, TileType type, TileType swappedColor = TileType.None)
        {
            return new HashSet<Vector2Int>(Area(pos, ShapeOf(type), swappedColor));
        }

        private List<Vector2Int> Area(Vector2Int centre, BlastShape shape, TileType colour)
        {
            // Always destroy the power-up itself
            List<Vector2Int> area = new List<Vector2Int> { centre };

            for (int x = 0; x < board.Width; x++)
            {
                for (int y = 0; y < board.Height; y++)
                {
                    Vector2Int slot = new Vector2Int(x, y);
                    TileType type = board.GetTile(x, y);

                    // Holes are not part of the board, so nothing there can be destroyed
                    if (slot == centre || type == TileType.Hole) continue;

                    int dx = Mathf.Abs(x - centre.x);
                    int dy = Mathf.Abs(y - centre.y);
                    bool reached = false;

                    switch (shape)
                    {
                        case BlastShape.Row: reached = dy == 0; break;
                        case BlastShape.Column: reached = dx == 0; break;
                        case BlastShape.Cross: reached = dx == 0 || dy == 0; break;
                        case BlastShape.WideCross: reached = dx <= 1 || dy <= 1; break;
                        case BlastShape.Square: reached = Mathf.Max(dx, dy) <= tntRadius; break;
                        case BlastShape.BigSquare: reached = Mathf.Max(dx, dy) <= bigTntRadius; break;
                        case BlastShape.Colour: reached = colour != TileType.None && type == colour; break;
                        case BlastShape.Board: reached = true; break;
                    }

                    if (reached) area.Add(slot);
                }
            }

            return area;
        }

        // The base colour with the most tiles on the board, not counting the slots given; the lowest one wins a tie
        public TileType MostCommonColour(HashSet<Vector2Int> except)
        {
            System.Array.Clear(countPerType, 0, countPerType.Length);

            for (int x = 0; x < board.Width; x++)
                for (int y = 0; y < board.Height; y++)
                    if (except == null || !except.Contains(new Vector2Int(x, y))) countPerType[(int)board.GetTile(x, y)]++;

            TileType best = TileType.None;
            int bestCount = 0;
            for (TileType colour = TileType.Red; colour <= TileType.Pink; colour++)
            {
                if (countPerType[(int)colour] > bestCount)
                {
                    best = colour;
                    bestCount = countPerType[(int)colour];
                }
            }

            return best;
        }
    }
}
