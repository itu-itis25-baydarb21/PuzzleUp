using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Core;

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

        [Header("Shake")]
        [SerializeField] private float rocketShake = 0.08f;
        [SerializeField] private float tntShake = 0.18f;
        [SerializeField] private float colorBombShake = 0.14f;
        [SerializeField] private float shakeDuration = 0.25f;

        // Drawn above the tiles, which use order 0
        private const int sortingOrder = 10;

        private ParticleSystem particles;
        private Sprite softSprite;
        private Material spriteMaterial;
        private readonly List<SpriteRenderer> flashPool = new List<SpriteRenderer>();

        private Camera shakeCamera;
        private Vector3 cameraRest;
        private Coroutine shakeRoutine;

        private void Awake()
        {
            spriteMaterial = new Material(Shader.Find("Sprites/Default"));
            softSprite = CreateSoftSprite();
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

        // A power-up going off where it stands
        public void PowerUp(Vector2Int position, TileType type, int boardWidth, int boardHeight, List<Vector2> targets)
        {
            Vector2 at = position;
            Color color = ColorFor(type);

            switch (type)
            {
                case TileType.RocketHorizontal:
                    Beam(new Vector2(-0.5f, at.y), new Vector2(boardWidth - 0.5f, at.y), color);
                    Shake(rocketShake);
                    break;

                case TileType.RocketVertical:
                    Beam(new Vector2(at.x, -0.5f), new Vector2(at.x, boardHeight - 0.5f), color);
                    Shake(rocketShake);
                    break;

                case TileType.TNT:
                    Ring(at, 3.4f, color);
                    Shake(tntShake);
                    break;

                case TileType.ColorBomb:
                    Ring(at, 2f, color);
                    foreach (Vector2 target in targets) Beam(at, target, color, 0.3f);
                    Shake(colorBombShake);
                    break;
            }

            Burst(at, type, true);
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

        private void Ring(Vector2 at, float size, Color color)
        {
            SpriteRenderer flash = TakeFlash();
            flash.sortingOrder = sortingOrder + 1;
            flash.transform.position = new Vector3(at.x, at.y, -0.4f);
            flash.transform.rotation = Quaternion.identity;

            StartCoroutine(Fade(flash, ringDuration, t =>
            {
                float scale = Mathf.Lerp(0.3f, size, Ease.OutCubic(t));
                flash.transform.localScale = new Vector3(scale, scale, 1f);
            }, color));
        }

        private IEnumerator Fade(SpriteRenderer flash, float duration, System.Action<float> shape, Color color)
        {
            flash.gameObject.SetActive(true);

            for (float t = 0f; t < 1f; t += Time.deltaTime / duration)
            {
                shape(t);
                flash.color = new Color(color.r, color.g, color.b, 1f - Ease.InCubic(t));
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
            renderer.sprite = softSprite;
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

        // A white blob with soft edges, one unit across, used for particles and flashes
        private static Sprite CreateSoftSprite()
        {
            const int size = 64;
            Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, false);
            texture.wrapMode = TextureWrapMode.Clamp;

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float alpha = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    texture.SetPixel(x, y, new Color(1f, 1f, 1f, alpha * alpha));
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
