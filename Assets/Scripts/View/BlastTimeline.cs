using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Systems;

namespace Match3Engine.View
{
    // When everything in an explosion happens on screen, in seconds from its start. The simulation settles
    // it all at once; this spreads it out, so a rocket clears tiles as it flies past them and a power-up
    // caught in a blast goes off when the blast gets there.
    public class BlastTimeline
    {
        // How fast an explosion travels, in seconds per slot
        public const float RocketSpeed = 0.035f;
        private const float tntSpeed = 0.045f;
        private const float boardSpeed = 0.06f;

        // A propeller takes a moment to get going, then this long per slot
        private const float takeOff = 0.3f;
        private const float flightSpeed = 0.045f;

        // A colour ball picks its tiles one by one, but never takes longer than this over it
        private const float ballStart = 0.1f;
        private const float ballSpread = 0.45f;
        private const float ballStep = 0.05f;

        // Once they have all turned, a short breath, then the volley
        private const float breath = 0.2f;
        private const float volleySpread = 0.6f;
        private const float volleyStep = 0.07f;

        // When each blast goes off, in the order of the list
        public readonly List<float> starts = new List<float>();

        // When a tile turned by a colour ball shows its new self; only for blasts that came from a ball
        public readonly Dictionary<Blast, float> turns = new Dictionary<Blast, float>();

        // When each slot is hit for the first time
        public readonly Dictionary<Vector2Int, float> reached = new Dictionary<Vector2Int, float>();

        // How long a propeller is in the air
        public static float FlightTime(Vector2Int from, Vector2Int to)
        {
            return takeOff + (to - from).magnitude * flightSpeed;
        }

        public BlastTimeline(List<Blast> blasts)
        {
            int volley = 0;
            foreach (Blast blast in blasts) if (blast.fromBall) volley++;

            float turnStep = volley > 0 ? Mathf.Min(ballStep, ballSpread / volley) : 0f;
            float fireStep = volley > 0 ? Mathf.Min(volleyStep, volleySpread / volley) : 0f;
            float volleyStart = ballStart + volley * turnStep + breath;
            int turned = 0;
            Dictionary<Blast, float> landings = new Dictionary<Blast, float>();

            for (int i = 0; i < blasts.Count; i++)
            {
                Blast blast = blasts[i];
                float start = 0f;

                if (blast.fromBall)
                {
                    turns[blast] = ballStart + turned * turnStep;
                    start = volleyStart + turned * fireStep;
                    turned++;
                }
                else if (blast.carriedBy != null) start = landings[blast.carriedBy];
                else if (i > 0) start = reached[blast.position];

                starts.Add(start);
                if (blast.shape == BlastShape.Propeller) landings[blast] = start + (blast.target.HasValue ? FlightTime(blast.position, blast.target.Value) : 0f);

                for (int s = 0; s < blast.slots.Count; s++)
                {
                    float time = start + Delay(blast, s, volleyStart);
                    float earlier;
                    if (!reached.TryGetValue(blast.slots[s], out earlier) || time < earlier) reached[blast.slots[s]] = time;
                }
            }

            // A power-up stays on the board until it goes off itself, even if something else got there first.
            // A colour ball stays until it is done with its tiles.
            for (int i = 0; i < blasts.Count; i++) reached[blasts[i].position] = starts[i] + Delay(blasts[i], 0, volleyStart);
        }

        // How long after the blast starts it reaches one of its slots
        private static float Delay(Blast blast, int index, float volleyStart)
        {
            Vector2Int offset = blast.slots[index] - blast.position;
            int distance = Mathf.Max(Mathf.Abs(offset.x), Mathf.Abs(offset.y));

            switch (blast.shape)
            {
                case BlastShape.Propeller: return blast.target == blast.slots[index] ? FlightTime(blast.position, blast.slots[index]) : distance * tntSpeed;
                case BlastShape.Square:
                case BlastShape.BigSquare: return distance * tntSpeed;
                case BlastShape.Board: return offset.magnitude * boardSpeed;
                case BlastShape.ColourToPowerUps: return index == 0 ? volleyStart : ballStart;

                case BlastShape.Colour:
                    float step = Mathf.Min(ballStep, ballSpread / blast.slots.Count);

                    // The ball itself goes last, after its tiles
                    return ballStart + (index == 0 ? blast.slots.Count : index - 1) * step;

                default: return distance * RocketSpeed;
            }
        }
    }
}
