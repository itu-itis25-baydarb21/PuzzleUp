using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using Match3Engine.Core;
using Match3Engine.Simulation;
using Match3Engine.Systems;

namespace Match3Engine.View
{
    // Points out a possible move when a person has not touched the board for a while. It picks any
    // move that makes a match, not the best one: it is there so nobody gets stuck, not to play for them.
    // Only on while a person plays; bots do not need it.
    public class HintTimer : MonoBehaviour
    {
        private const float firstHintAfter = 5f;
        private const float repeatEvery = 3f;

        private GameController game;
        private float nextHint;

        // The same move is pointed out until the player does something
        private MoveHint hint;

        public void Watch(GameController controller)
        {
            game = controller;
            enabled = false;
        }

        private void OnEnable()
        {
            StartOver();
        }

        private void Update()
        {
            bool touching = Pointer.current != null && Pointer.current.press.isPressed;
            if (touching || game.IsBusy || game.Progress == null || game.Progress.State != LevelState.Playing)
            {
                StartOver();
                return;
            }

            nextHint -= Time.deltaTime;
            if (nextHint > 0f) return;

            if (hint == null) hint = Choose(game.Simulation);
            if (hint != null) game.boardView.ShowHint(hint);
            nextHint = repeatEvery;
        }

        private void StartOver()
        {
            nextHint = firstHintAfter;
            hint = null;
        }

        // Any move that makes a match; one with a power-up only if there is no other
        public static MoveHint Choose(GameSimulation simulation)
        {
            List<Move> all = simulation.GetValidMoves();
            List<Move> matches = all.FindAll(move => !IsPowerUp(simulation, move.a) && !IsPowerUp(simulation, move.b));

            List<Move> from = matches.Count > 0 ? matches : all;
            return from.Count > 0 ? simulation.HintFor(from[Random.Range(0, from.Count)]) : null;
        }

        private static bool IsPowerUp(GameSimulation simulation, Vector2Int slot)
        {
            return TileTypes.IsPowerUp(simulation.Board.GetTile(slot.x, slot.y));
        }
    }
}
