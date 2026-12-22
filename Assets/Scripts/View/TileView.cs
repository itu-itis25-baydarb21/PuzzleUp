using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Core;

namespace Match3Engine.View
{
    public class TileView : MonoBehaviour
    {
        public SpriteRenderer spriteRenderer;
        private Vector2 targetPosition;

        // Falling uses real acceleration instead of a tween, so it reads as gravity
        private const float dropAcceleration = 50f;
        private const float maxDropSpeed = 25f;
        private float dropSpeed;

        // Feel tunables, in seconds and multiples of the tile's normal size
        private const float slideDuration = 0.18f;
        private const float popGrowDuration = 0.06f;
        private const float popShrinkDuration = 0.12f;
        private const float popPeakScale = 1.25f;
        private const float popInDuration = 0.28f;
        private const float landSquashDuration = 0.14f;
        private const float landSquash = 0.82f;
        private const float wobbleDuration = 0.22f;
        private const float wobbleAngle = 14f;
        private const float chargeDuration = 0.5f;
        private const float chargeScale = 1.35f;
        private const float hintDuration = 1.1f;
        private const float hintScale = 0.1f;
        private const float hintReach = 0.2f;
        private const float breathScale = 0.05f;
        private const float breathSpeed = 3.5f;

        // Power-ups breathe while they wait, so they stand out from the plain tiles
        private bool breathes;

        // The scale that makes the current sprite fill its slot; every effect returns to it
        private Vector3 baseScale = Vector3.one;

        private Coroutine slideRoutine;
        private Coroutine feelRoutine;

        public bool IsDropping { get; private set; }

        // Where a drop is headed, one slot after another: straight falls and diagonal slides
        private readonly List<Vector2> dropPath = new List<Vector2>();

        public void UpdateVisuals(TileType type, Sprite sprite)
        {
            StopFeel();
            breathes = TileTypes.IsPowerUp(type);

            if (type == TileType.None || sprite == null)
            {
                spriteRenderer.sprite = null;
            }
            else
            {
                spriteRenderer.sprite = sprite;

                float spriteWidth = sprite.bounds.size.x;
                float spriteHeight = sprite.bounds.size.y;
                // A little smaller than the slot, so the cell behind shows around each tile
                float targetSize = 0.88f;
                float finalScale = Mathf.Min(targetSize / spriteWidth, targetSize / spriteHeight);
                baseScale = new Vector3(finalScale, finalScale, 1f);
            }

            transform.localScale = baseScale;
        }

        // Slides to a slot with an eased motion, as in a swap
        public void MoveToPosition(Vector2 targetPos)
        {
            targetPosition = targetPos;
            IsDropping = false;

            if (slideRoutine != null) StopCoroutine(slideRoutine);

            Vector3 from = transform.position;
            Vector3 to = new Vector3(targetPos.x, targetPos.y, from.z);
            if ((to - from).sqrMagnitude < 0.0001f)
            {
                transform.position = to;
                slideRoutine = null;
                return;
            }

            slideRoutine = StartCoroutine(Ease.Tween(slideDuration, t => transform.position = Vector3.LerpUnclamped(from, to, t), Ease.OutCubic));
        }

        // Jumping straight to a spot with no animation
        public void SnapToPosition(Vector2 pos)
        {
            StopSlide();
            targetPosition = pos;
            IsDropping = false;
            transform.position = new Vector3(pos.x, pos.y, transform.position.z);
        }

        // Falling down to a slot from wherever I currently am
        public void DropToPosition(Vector2 targetPos)
        {
            DropAlong(new List<Vector2> { targetPos });
        }

        // Falling through a list of slots in turn, gathering speed like a real fall
        public void DropAlong(List<Vector2> path)
        {
            if (path.Count == 0) return;

            StopSlide();
            dropPath.Clear();
            dropPath.AddRange(path);
            targetPosition = path[path.Count - 1];
            dropSpeed = 0f;
            IsDropping = true;
        }

        // Destroyed: a quick swell, then shrinking to nothing. The sprite is cleared at the end.
        public void PopOut()
        {
            StopFeel();
            breathes = false;
            feelRoutine = StartCoroutine(PopOutRoutine());
        }

        // Plays a feel animation and notes when it is over
        private IEnumerator Feel(IEnumerator animation)
        {
            yield return animation;
            feelRoutine = null;
        }

        // A colour ball working: swells while it shakes faster and faster
        public void Charge()
        {
            StopFeel();
            feelRoutine = StartCoroutine(Feel(Ease.Tween(chargeDuration, t =>
            {
                transform.localScale = baseScale * Mathf.Lerp(1f, chargeScale, t);
                transform.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * t * Mathf.PI * 12f) * wobbleAngle);
            }, t => t)));
        }

        // Part of a move the player is shown: swells twice, and the tile to drag leans the way it should go
        public void Beckon(Vector2 towards)
        {
            StopFeel();
            StopSlide();

            Vector3 home = new Vector3(targetPosition.x, targetPosition.y, transform.position.z);
            Vector3 lean = new Vector3(towards.x, towards.y, 0f) * hintReach;

            feelRoutine = StartCoroutine(Feel(Ease.Tween(hintDuration, t => transform.localScale = baseScale * (1f + hintScale * Wave(t)), t => t)));
            slideRoutine = StartCoroutine(Ease.Tween(hintDuration, t => transform.position = home + lean * Wave(t), t => t));
        }

        // Up and back down, twice
        private static float Wave(float t)
        {
            float wave = Mathf.Sin(t * Mathf.PI * 2f);
            return wave * wave;
        }

        private IEnumerator PopOutRoutine()
        {
            Vector3 peak = baseScale * popPeakScale;
            yield return Ease.Tween(popGrowDuration, t => transform.localScale = Vector3.LerpUnclamped(baseScale, peak, t), Ease.OutCubic);
            yield return Ease.Tween(popShrinkDuration, t => transform.localScale = Vector3.LerpUnclamped(peak, Vector3.zero, t), Ease.InCubic);

            spriteRenderer.sprite = null;
            transform.localScale = baseScale;
            feelRoutine = null;
        }

        // Appearing in place, as a new power-up does: grows from nothing with a small overshoot
        public void PopIn()
        {
            StopFeel();
            feelRoutine = StartCoroutine(Feel(Ease.Tween(popInDuration, t => transform.localScale = Vector3.LerpUnclamped(Vector3.zero, baseScale, t), Ease.OutBack)));
        }

        // Hit but not broken, as a strong crate: a short shake
        public void Wobble()
        {
            StopFeel();
            feelRoutine = StartCoroutine(Feel(Ease.Tween(wobbleDuration, t =>
            {
                float angle = Mathf.Sin(t * Mathf.PI * 4f) * wobbleAngle * (1f - t);
                transform.localRotation = Quaternion.Euler(0f, 0f, angle);
            }, t => t)));
        }

        private void StopSlide()
        {
            if (slideRoutine != null) StopCoroutine(slideRoutine);
            slideRoutine = null;
        }

        private void StopFeel()
        {
            if (feelRoutine != null) StopCoroutine(feelRoutine);
            feelRoutine = null;
            transform.localRotation = Quaternion.identity;
            transform.localScale = baseScale;
        }

        private void Update()
        {
            if (!IsDropping)
            {
                if (breathes && feelRoutine == null) transform.localScale = baseScale * (1f + breathScale * Mathf.Sin(Time.time * breathSpeed));
                return;
            }

            dropSpeed = Mathf.Min(dropSpeed + dropAcceleration * Time.deltaTime, maxDropSpeed);
            float travel = dropSpeed * Time.deltaTime;

            Vector2 position = transform.position;
            while (travel > 0f && dropPath.Count > 0)
            {
                Vector2 next = dropPath[0];
                float distance = Vector2.Distance(position, next);

                if (travel < distance)
                {
                    position = Vector2.MoveTowards(position, next, travel);
                    travel = 0f;
                }
                else
                {
                    // Reached this slot; carry on towards the next one with what is left
                    position = next;
                    travel -= distance;
                    dropPath.RemoveAt(0);
                }
            }

            transform.position = new Vector3(position.x, position.y, transform.position.z);

            if (dropPath.Count == 0)
            {
                IsDropping = false;
                Land();
            }
        }

        // A squash on landing, wider and shorter, springing back
        private void Land()
        {
            if (spriteRenderer.sprite == null) return;

            StopFeel();
            Vector3 squashed = new Vector3(baseScale.x * (2f - landSquash), baseScale.y * landSquash, 1f);
            feelRoutine = StartCoroutine(Feel(Ease.Tween(landSquashDuration, t => transform.localScale = Vector3.LerpUnclamped(squashed, baseScale, t), Ease.OutBack)));
        }
    }
}
