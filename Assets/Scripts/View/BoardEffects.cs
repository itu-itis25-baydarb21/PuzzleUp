using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Core;
using Match3Engine.Systems;

namespace Match3Engine.View
{
    // Colour used for a tile type's particles and beams
    [System.Serializable]
    public struct TileColor
    {
        public TileType type;
        public Color color;
    }

    // Everything that flashes, flies or shakes on the board: particle bursts, power-up beams and
    // rings, and camera shake. One particle system and one pool of sprites, reused for every event.
    public class BoardEffects : MonoBehaviour
    {
        [Tooltip("Particle and beam colour per tile type. Types not listed use the fallback.")]
        [SerializeField] private TileColor[] tileColors;
        [SerializeField] private Color fallbackColor = new Color(1f, 0.95f, 0.8f);

        [Header("Bursts")]
        [SerializeField] private int particlesPerTile = 10;
        [SerializeField] private int particlesPerPowerUp = 30;

        [Header("Power-ups")]
        [SerializeField] private float beamDuration = 0.35f;
        [SerializeField] private float beamWidth = 0.95f;
        [SerializeField] private float ringDuration = 0.4f;
        [SerializeField] private Color fireColor = new Color(1f, 0.6f, 0.15f);

        [Header("Shake")]
        [SerializeField] private float rocketShake = 0.08f;
        [SerializeField] private float tntShake = 0.18f;
        [SerializeField] private float colorBombShake = 0.14f;
        [SerializeField] private float shakeDuration = 0.25f;

        // Degrees per second
        private const float propellerSpin = 1080f;

        // Drawn above the tiles, which use order 0
        private const int sortingOrder = 10;

        private ParticleSystem particles;
        private Sprite softSprite;
        private Sprite ringSprite;
        private Material spriteMaterial;
        private readonly List<SpriteRenderer> flashPool = new List<SpriteRenderer>();

        private Camera shakeCamera;
        private Vector3 cameraRest;
        private Coroutine shakeRoutine;

        private void Awake()
        {
            spriteMaterial = new Material(Shader.Find("Sprites/Default"));
            softSprite = CreateSprite(64, distance => Mathf.Pow(Mathf.Clamp01(1f - distance), 2f));
            ringSprite = CreateSprite(128, distance => Mathf.Pow(Mathf.Clamp01(1f - Mathf.Abs(distance - 0.85f) / 0.15f), 1.5f));
            particles = CreateParticleSystem();
        }

        // ---------- Public effects ----------

        // Small coloured pieces flying out of a destroyed tile
        public void Burst(Vector2 position, TileType type, bool big = false)
        {
            ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
            emit.position = new Vector3(position.x, position.y, -0.5f);
            emit.startColor = ColorFor(type);
            emit.applyShapeToPosition = true;
            particles.Emit(emit, big ? particlesPerPowerUp : particlesPerTile);
        }

        // A power-up going off where it stands, drawn after what it really covers
        public void Explode(Blast blast, int boardWidth, int boardHeight, System.Func<TileType, Sprite> spriteFor)
        {
            Vector2 at = blast.position;
            Color color = ColorFor(blast.type);

            switch (blast.shape)
            {
                case BlastShape.Row:
                    FlyRockets(at, true, boardWidth, boardHeight, spriteFor);
                    Shake(rocketShake);
                    break;

                case BlastShape.Column:
                    FlyRockets(at, false, boardWidth, boardHeight, spriteFor);
                    Shake(rocketShake);
                    break;

                case BlastShape.Cross:
                    FlyRockets(at, true, boardWidth, boardHeight, spriteFor);
                    FlyRockets(at, false, boardWidth, boardHeight, spriteFor);
                    Ring(at, 2.5f, ColorFor(TileType.RocketHorizontal));
                    Shake(rocketShake * 1.5f);
                    break;

                case BlastShape.WideCross:
                    for (int i = -1; i <= 1; i++)
                    {
                        FlyRockets(at + Vector2.up * i, true, boardWidth, boardHeight, spriteFor);
                        FlyRockets(at + Vector2.right * i, false, boardWidth, boardHeight, spriteFor);
                    }
                    Fireball(at, 4f);
                    Shake(tntShake * 1.4f);
                    break;

                case BlastShape.Propeller:
                    Ring(at, 2.2f, color);
                    if (blast.target.HasValue) FlyPropeller(blast, spriteFor);
                    break;

                case BlastShape.Square:
                    Fireball(at, 3.4f);
                    Shake(tntShake);
                    break;

                case BlastShape.BigSquare:
                    Fireball(at, 8f);
                    Ring(at, 5f, color);
                    Shake(tntShake * 1.8f);
                    break;

                case BlastShape.Colour:
                case BlastShape.ColourToPowerUps:
                    Ring(at, 2f, color);
                    Shake(colorBombShake);
                    break;

                case BlastShape.Board:
                    float reach = 2.2f * Mathf.Max(boardWidth, boardHeight);
                    Glow(at, reach * 0.8f, color);
                    Ring(at, reach, Color.white);
                    Ring(at, reach * 0.7f, color);
                    Shake(tntShake * 2f);
                    break;
            }

            Burst(at, blast.type, true);
        }

        // A colour ball reaching out to one tile
        public void Zap(Vector2 from, Vector2 to)
        {
            Beam(from, to, ColorFor(TileType.ColorBomb), 0.3f);
            Ring(to, 1.6f, ColorFor(TileType.ColorBomb));
        }

        // Two rockets leave in opposite directions, as fast as BlastTimeline clears the tiles they pass
        private void FlyRockets(Vector2 at, bool alongRow, int boardWidth, int boardHeight, System.Func<TileType, Sprite> spriteFor)
        {
            // The outer rows of a wide cross may lie off the board
            if (at.x < 0f || at.y < 0f || at.x > boardWidth - 1f || at.y > boardHeight - 1f) return;

            TileType type = alongRow ? TileType.RocketHorizontal : TileType.RocketVertical;
            Vector2 direction = alongRow ? Vector2.right : Vector2.up;
            float before = alongRow ? at.x : at.y;
            float after = (alongRow ? boardWidth : boardHeight) - 1f - before;
            Color color = ColorFor(type);

            Beam(at - direction * (before + 0.5f), at + direction * (after + 0.5f), color);
            Fly(spriteFor(type), at, direction, after + 1.5f, 0f);
            Fly(spriteFor(type), at, -direction, before + 1.5f, 180f);
        }

        private void Fly(Sprite sprite, Vector2 from, Vector2 direction, float distance, float angle)
        {
            if (sprite == null) return;

            SpriteRenderer rocket = TakeFlash();
            rocket.sprite = sprite;
            rocket.sortingOrder = sortingOrder + 3;
            rocket.transform.rotation = Quaternion.Euler(0f, 0f, angle);

            Vector3 size = sprite.bounds.size;
            float scale = 0.95f / Mathf.Max(size.x, size.y);
            rocket.transform.localScale = new Vector3(scale, scale, 1f);

            StartCoroutine(Fade(rocket, distance * BlastTimeline.RocketSpeed, t =>
            {
                Vector2 now = from + direction * (distance * t);
                rocket.transform.position = new Vector3(now.x, now.y, -0.45f);
            }, Color.white));
        }

        // Spins up off the board, swings over in an arc and comes down on its target, with its cargo under it
        private void FlyPropeller(Blast blast, System.Func<TileType, Sprite> spriteFor)
        {
            Vector2 from = blast.position;
            Vector2 to = blast.target.Value;
            Vector2 side = Vector2.Perpendicular(to - from) * 0.18f;
            float duration = BlastTimeline.FlightTime(blast.position, blast.target.Value);
            float spin = duration * propellerSpin;

            Glide(spriteFor(TileType.Propeller), from, to, side, duration, 1f, spin, 5);
            if (blast.cargo != TileType.None) Glide(spriteFor(blast.cargo), from, to, side, duration, 0.75f, 0f, 4);

            StartCoroutine(Later(duration, () =>
            {
                Ring(to, 1.8f, ColorFor(TileType.Propeller));
                if (blast.cargo == TileType.None) Shake(rocketShake);
            }));
        }

        private void Glide(Sprite sprite, Vector2 from, Vector2 to, Vector2 side, float duration, float size, float spin, int orderOffset)
        {
            if (sprite == null) return;

            SpriteRenderer flyer = TakeFlash();
            flyer.sprite = sprite;
            flyer.sortingOrder = sortingOrder + orderOffset;
            float fit = size / Mathf.Max(sprite.bounds.size.x, sprite.bounds.size.y);

            StartCoroutine(Fade(flyer, duration, t =>
            {
                // Hangs for a moment, then goes; largest half way, as if nearer to the player
                float gone = t * t * (3f - 2f * t);
                float height = Mathf.Sin(Mathf.PI * t);
                Vector2 now = Vector2.Lerp(from, to, gone) + side * height;

                flyer.transform.position = new Vector3(now.x, now.y, -0.45f);
                flyer.transform.rotation = Quaternion.Euler(0f, 0f, -spin * t);
                float scale = fit * (1f + 0.45f * height);
                flyer.transform.localScale = new Vector3(scale, scale, 1f);
            }, Color.white, false));
        }

        private static IEnumerator Later(float seconds, System.Action action)
        {
            yield return new WaitForSeconds(seconds);
            action();
        }

        // A white-hot middle inside an orange ball, and the shock wave running ahead of it
        private void Fireball(Vector2 at, float size)
        {
            Glow(at, size * 1.3f, fireColor);
            Glow(at, size * 0.7f, Color.white);
            Ring(at, size * 1.25f, ColorFor(TileType.TNT));
        }

        // The level is won: a fountain of confetti in every tile colour
        public void Celebrate(Vector2 centre)
        {
            const int pieces = 60;

            for (int i = 0; i < pieces; i++)
            {
                ParticleSystem.EmitParams emit = new ParticleSystem.EmitParams();
                emit.position = new Vector3(centre.x + Random.Range(-2f, 2f), centre.y - 1f, -0.5f);
                emit.velocity = new Vector3(Random.Range(-3f, 3f), Random.Range(6f, 10f), 0f);
                emit.startLifetime = Random.Range(1f, 1.6f);
                emit.startSize = Random.Range(0.18f, 0.32f);
                emit.startColor = tileColors != null && tileColors.Length > 0 ? tileColors[Random.Range(0, tileColors.Length)].color : fallbackColor;
                particles.Emit(emit, 1);
            }

            Shake(0.06f);
        }

        public void Shake(float amplitude)
        {
            if (shakeCamera == null) shakeCamera = Camera.main;
            if (shakeCamera == null) return;

            // A shake already running is replaced, measured from the same resting point
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            else cameraRest = shakeCamera.transform.position;

            shakeRoutine = StartCoroutine(ShakeRoutine(amplitude));
        }

        // The camera is re-centred when a level starts, so the shake must forget its old resting point
        public void ResetCamera()
        {
            if (shakeRoutine != null) StopCoroutine(shakeRoutine);
            shakeRoutine = null;
        }

        // ---------- Building blocks ----------

        // A coloured glow with a bright white core, so it reads on any background
        private void Beam(Vector2 from, Vector2 to, Color color, float width = -1f)
        {
            float thickness = width > 0f ? width : beamWidth;
            BeamLayer(from, to, color, thickness, 0);
            BeamLayer(from, to, Color.white, thickness * 0.35f, 1);
        }

        private void BeamLayer(Vector2 from, Vector2 to, Color color, float thickness, int orderOffset)
        {
            SpriteRenderer flash = TakeFlash();
            flash.sprite = softSprite;
            flash.sortingOrder = sortingOrder + 1 + orderOffset;
            Vector2 middle = (from + to) / 2f;
            Vector2 span = to - from;

            flash.transform.position = new Vector3(middle.x, middle.y, -0.4f);
            flash.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(span.y, span.x) * Mathf.Rad2Deg);

            StartCoroutine(Fade(flash, beamDuration, t =>
            {
                // Shoots out to full length, then thins away
                float length = span.magnitude * Mathf.Min(1f, t * 3f);
                flash.transform.localScale = new Vector3(Mathf.Max(0.01f, length), thickness * (1f - t), 1f);
            }, color));
        }

        // A soft ball of light that swells and fades
        private void Glow(Vector2 at, float size, Color color)
        {
            Grow(softSprite, at, size, color, 1);
        }

        // A thin circle running outwards
        private void Ring(Vector2 at, float size, Color color)
        {
            Grow(ringSprite, at, size, color, 2);
        }

        private void Grow(Sprite sprite, Vector2 at, float size, Color color, int orderOffset)
        {
            SpriteRenderer flash = TakeFlash();
            flash.sprite = sprite;
            flash.sortingOrder = sortingOrder + orderOffset;
            flash.transform.position = new Vector3(at.x, at.y, -0.4f);
            flash.transform.rotation = Quaternion.identity;

            StartCoroutine(Fade(flash, ringDuration, t =>
            {
                float scale = Mathf.Lerp(0.3f, size, Ease.OutCubic(t));
                flash.transform.localScale = new Vector3(scale, scale, 1f);
            }, color));
        }

        private IEnumerator Fade(SpriteRenderer flash, float duration, System.Action<float> shape, Color color, bool fades = true)
        {
            flash.gameObject.SetActive(true);

            for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
            {
                shape(t);
                flash.color = new Color(color.r, color.g, color.b, fades ? 1f - Ease.InCubic(t) : 1f);
                yield return null;
            }

            flash.gameObject.SetActive(false);
        }

        private IEnumerator ShakeRoutine(float amplitude)
        {
            Transform cam = shakeCamera.transform;

            for (float t = 0f; t < 1f; t += Time.deltaTime / shakeDuration)
            {
                Vector2 offset = Random.insideUnitCircle * amplitude * (1f - t);
                cam.position = cameraRest + new Vector3(offset.x, offset.y, 0f);
                yield return null;
            }

            cam.position = cameraRest;
            shakeRoutine = null;
        }

        private SpriteRenderer TakeFlash()
        {
            foreach (SpriteRenderer flash in flashPool)
            {
                if (!flash.gameObject.activeSelf) return flash;
            }

            GameObject go = new GameObject("Flash");
            go.transform.SetParent(transform, false);
            SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
            renderer.sharedMaterial = spriteMaterial;
            renderer.sortingOrder = sortingOrder;
            go.SetActive(false);
            flashPool.Add(renderer);
            return renderer;
        }

        private Color ColorFor(TileType type)
        {
            if (tileColors != null)
            {
                foreach (TileColor entry in tileColors)
                    if (entry.type == type) return entry.color;
            }
            return fallbackColor;
        }

        // ---------- Made once at start-up ----------

        // A white round shape one unit across, see-through as told by the distance from its middle (1 at the edge)
        private static Sprite CreateSprite(int size, System.Func<float, float> alphaAt)
        {
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alphaAt(Mathf.Sqrt(dx * dx + dy * dy))));
                }
            }

            texture.Apply();
            return Sprite.Create(texture, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f), size);
        }

        private ParticleSystem CreateParticleSystem()
        {
            GameObject go = new GameObject("Bursts");
            go.transform.SetParent(transform, false);
            ParticleSystem system = go.AddComponent<ParticleSystem>();
            system.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = system.main;
            main.playOnAwake = false;
            // Always running with nothing emitting on its own, so Emit() pieces always get simulated
            main.loop = true;
            main.duration = 1f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.6f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 4.5f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.26f);
            main.gravityModifier = 0.8f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 800;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Circle;
            shape.radius = 0.2f;

            // Shrinks to nothing and fades, so pieces never blink out
            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = system.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            ParticleSystem.ColorOverLifetimeModule colorOverLifetime = system.colorOverLifetime;
            colorOverLifetime.enabled = true;
            Gradient fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.5f), new GradientAlphaKey(0f, 1f) });
            colorOverLifetime.color = fade;

            ParticleSystemRenderer renderer = go.GetComponent<ParticleSystemRenderer>();
            Material material = new Material(spriteMaterial);
            material.mainTexture = softSprite.texture;
            renderer.sharedMaterial = material;
            renderer.sortingOrder = sortingOrder;

            system.Play();
            return system;
        }
    }
}
