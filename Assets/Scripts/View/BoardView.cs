using System.Collections.Generic;
using UnityEngine;
using Match3Engine.Core;
using Match3Engine.Simulation;
using Match3Engine.Systems;

namespace Match3Engine.View
{
    // My view grid that visualizes the data grid.
    public class BoardView : MonoBehaviour
    {
        [Header("References")]
        public GameObject tilePrefab;
        public Transform boardParent;

        [Header("Look")]
        [Tooltip("Rounded square drawn behind every slot that is part of the board.")]
        public Sprite cellSprite;
        public Color cellLight = new Color(0.78f, 0.88f, 1f, 0.92f);
        public Color cellDark = new Color(0.66f, 0.79f, 0.98f, 0.92f);

        [Tooltip("Drawn a little larger under each cell, so together they make a frame that follows the board's shape.")]
        public Color frameColor = new Color(0.1f, 0.2f, 0.45f, 0.85f);
        [Range(1f, 1.3f)] public float frameSize = 1.14f;

        [Tooltip("Fills the whole view behind the board.")]
        public Sprite backgroundSprite;

        // This is my visual grid mirroring the data grid structure
        private TileView[,] tileViews;
        private BoardModel dataModel;
        private GameObject boardMask;

        // One sprite per slot for the ice layer, drawn behind the tiles
        private SpriteRenderer[,] iceViews;

        // One sprite per slot for chains, drawn over the tiles
        private SpriteRenderer[,] chainViews;

        // The cells and frame pieces behind the board, rebuilt with it
        private readonly List<GameObject> cellObjects = new List<GameObject>();
        private SpriteRenderer background;

        // Drawing order, back to front: background, frame, cells, ice, tiles (0), effects
        private const int backgroundOrder = -20;
        private const int frameOrder = -12;
        private const int cellOrder = -11;

        public void InitializeBoard(BoardModel model)
        {
            // Clearing out the tiles and mask of the level that was shown before, if any
            if (tileViews != null)
            {
                foreach (TileView oldView in tileViews) Destroy(oldView.gameObject);
            }
            if (boardMask != null) Destroy(boardMask);
            if (iceViews != null)
            {
                foreach (SpriteRenderer oldIce in iceViews) if (oldIce != null) Destroy(oldIce.gameObject);
            }
            if (chainViews != null)
            {
                foreach (SpriteRenderer oldChain in chainViews) if (oldChain != null) Destroy(oldChain.gameObject);
            }

            dataModel = model;
            tileViews = new TileView[model.Width, model.Height];
            iceViews = new SpriteRenderer[model.Width, model.Height];
            chainViews = new SpriteRenderer[model.Width, model.Height];

            CreateBoardMask(model.Width, model.Height);

            // Spawning the initial visual grid based on my data model dimensions
            for (int x = 0; x < model.Width; x++)
            {
                for (int y = 0; y < model.Height; y++)
                {
                    Vector2 pos = new Vector2(x, y);
                    GameObject newTile = Instantiate(tilePrefab, pos, Quaternion.identity, boardParent);
                    tileViews[x, y] = newTile.GetComponent<TileView>();

                    // New tiles wait above the board, so they must stay hidden until they fall inside it
                    tileViews[x, y].spriteRenderer.maskInteraction = SpriteMaskInteraction.VisibleInsideMask;
                }
            }

            BuildCells(model);
        }

        // A checkerboard of cells inside a frame, skipping holes so the board's real shape shows
        private void BuildCells(BoardModel model)
        {
            foreach (GameObject old in cellObjects) Destroy(old);
            cellObjects.Clear();
            if (cellSprite == null) return;

            for (int x = 0; x < model.Width; x++)
            {
                for (int y = 0; y < model.Height; y++)
                {
                    if (model.GetTile(x, y) == TileType.Hole) continue;

                    cellObjects.Add(CreateCellSprite("Frame " + x + "," + y, x, y, frameSize, frameColor, frameOrder));
                    cellObjects.Add(CreateCellSprite("Cell " + x + "," + y, x, y, 0.98f, (x + y) % 2 == 0 ? cellLight : cellDark, cellOrder));
                }
            }
        }

        private GameObject CreateCellSprite(string name, int x, int y, float size, Color color, int order)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(boardParent, false);
            go.transform.position = new Vector3(x, y, 0.2f);

            SpriteRenderer renderer = go.AddComponent<SpriteRenderer>();
            renderer.sprite = cellSprite;
            renderer.color = color;
            renderer.sortingOrder = order;

            Vector3 spriteSize = cellSprite.bounds.size;
            go.transform.localScale = new Vector3(size / spriteSize.x, size / spriteSize.y, 1f);
            return go;
        }

        // Fills the camera's whole view with the backdrop, cropping what sticks out rather than stretching it
        private void FitBackground(Camera cam)
        {
            if (backgroundSprite == null) return;

            if (background == null)
            {
                GameObject go = new GameObject("Background");
                go.transform.SetParent(cam.transform, false);
                background = go.AddComponent<SpriteRenderer>();
                background.sprite = backgroundSprite;
                background.sortingOrder = backgroundOrder;
            }

            background.transform.localPosition = new Vector3(0f, 0f, 20f);

            float height = cam.orthographicSize * 2f;
            float width = height * cam.aspect;
            Vector3 spriteSize = backgroundSprite.bounds.size;

            // A little bigger than the view, so a camera shake never shows an edge
            float cover = Mathf.Max(width / spriteSize.x, height / spriteSize.y) * 1.1f;
            background.transform.localScale = new Vector3(cover, cover, 1f);
        }

        // Points my existing tiles at a different data grid of the same size, for a restarted level
        public void SetBoard(BoardModel model)
        {
            dataModel = model;
        }

        // A mask the exact size of the board, so tiles are only drawn while they are inside it
        private void CreateBoardMask(int width, int height)
        {
            Texture2D maskTexture = Texture2D.whiteTexture;
            Sprite maskSprite = Sprite.Create(
                maskTexture,
                new Rect(0, 0, maskTexture.width, maskTexture.height),
                new Vector2(0.5f, 0.5f),
                maskTexture.width);

            GameObject maskObject = new GameObject("BoardMask");
            maskObject.transform.SetParent(boardParent, false);
            maskObject.transform.position = new Vector3((width - 1) / 2f, (height - 1) / 2f, 0f);
            maskObject.transform.localScale = new Vector3(width, height, 1f);
            maskObject.AddComponent<SpriteMask>().sprite = maskSprite;

            boardMask = maskObject;
        }

        // True while any tile is still falling
        public bool IsDropping
        {
            get
            {
                foreach (TileView view in tileViews)
                {
                    if (view.IsDropping) return true;
                }
                return false;
            }
        }

        // Replaying a refill. Each event moves my tile views around the grid exactly as the model
        // moved the tiles; meanwhile every view collects the slots it passes through, and at the end
        // each one falls along its own path, so straight falls and diagonal slides all animate.
        public void PlayRefill(List<RefillEvent> events, System.Func<TileType, Sprite> getSpriteFunc)
        {
            Dictionary<TileView, List<Vector2>> paths = new Dictionary<TileView, List<Vector2>>();
            int[] stackedInColumn = new int[dataModel.Width];

            foreach (RefillEvent refill in events)
            {
                if (refill.spawned)
                {
                    // A new tile starts stacked above its column and falls in
                    Vector2Int slot = refill.to;
                    TileView view = tileViews[slot.x, slot.y];

                    view.UpdateVisuals(refill.type, getSpriteFunc(refill.type));
                    view.SnapToPosition(new Vector2(slot.x, dataModel.Height + stackedInColumn[slot.x]));
                    stackedInColumn[slot.x]++;

                    paths[view] = new List<Vector2> { slot };
                    continue;
                }

                TileView movingView = tileViews[refill.from.x, refill.from.y];
                TileView emptyView = tileViews[refill.to.x, refill.to.y];

                tileViews[refill.to.x, refill.to.y] = movingView;
                tileViews[refill.from.x, refill.from.y] = emptyView;

                // The empty view has no sprite, so it can jump to its new slot unnoticed
                emptyView.SnapToPosition(refill.from);

                List<Vector2> path;
                if (!paths.TryGetValue(movingView, out path))
                {
                    path = new List<Vector2>();
                    paths[movingView] = path;
                }
                path.Add(refill.to);
            }

            foreach (KeyValuePair<TileView, List<Vector2>> entry in paths) entry.Key.DropAlong(entry.Value);
        }

        // A chain that broke disappears; the tile it held stays
        public void ClearChains(List<Vector2Int> slots)
        {
            foreach (Vector2Int slot in slots) chainViews[slot.x, slot.y].enabled = false;
        }

        // Destroyed tiles just lose their sprite. Their views stay in the grid to be reused.
        // Ice that broke simply disappears
        public void ClearIce(List<Vector2Int> slots)
        {
            foreach (Vector2Int slot in slots) iceViews[slot.x, slot.y].enabled = false;
        }

        // Destroyed tiles pop away and lose their sprite. Their views stay in the grid to be reused.
        public void ClearTiles(List<PlacedTile> destroyedTiles)
        {
            foreach (PlacedTile destroyed in destroyedTiles)
            {
                tileViews[destroyed.position.x, destroyed.position.y].PopOut();
            }
        }

        // A power-up created by a match grows into its slot
        public void ShowNewPowerUps(List<PlacedTile> powerUps, System.Func<TileType, Sprite> getSpriteFunc)
        {
            PlaceTiles(powerUps, getSpriteFunc);
            foreach (PlacedTile powerUp in powerUps) tileViews[powerUp.position.x, powerUp.position.y].PopIn();
        }

        // A colour ball gathering itself up before it goes
        public void Charge(Vector2Int slot)
        {
            tileViews[slot.x, slot.y].Charge();
        }

        // Points out a move to a player who has been looking for one
        public void ShowHint(MoveHint hint)
        {
            foreach (Vector2Int slot in hint.tiles)
                tileViews[slot.x, slot.y].Beckon(slot == hint.from ? hint.to - hint.from : Vector2.zero);
        }

        // A strong crate that took a hit shows its weaker self and shakes
        public void HitCrates(List<PlacedTile> crates, System.Func<TileType, Sprite> getSpriteFunc)
        {
            PlaceTiles(crates, getSpriteFunc);
            foreach (PlacedTile crate in crates) tileViews[crate.position.x, crate.position.y].Wobble();
        }

        // Showing a tile that appears in place, like a power-up created by a match
        public void PlaceTiles(List<PlacedTile> placedTiles, System.Func<TileType, Sprite> getSpriteFunc)
        {
            foreach (PlacedTile placed in placedTiles)
            {
                tileViews[placed.position.x, placed.position.y].UpdateVisuals(placed.type, getSpriteFunc(placed.type));
            }
        }

        // Full repaint straight from the data grid. Only correct while nothing is animating.
        public void SyncVisualsWithData(System.Func<TileType, Sprite> getSpriteFunc)
        {
            for (int x = 0; x < dataModel.Width; x++)
            {
                for (int y = 0; y < dataModel.Height; y++)
                {
                    TileType currentType = dataModel.GetTile(x, y);
                    Sprite targetSprite = getSpriteFunc(currentType);

                    // Updating each visual tile to match my data grid
                    tileViews[x, y].UpdateVisuals(currentType, targetSprite);
                    tileViews[x, y].MoveToPosition(new Vector2(x, y));

                    ShowIce(x, y, getSpriteFunc(TileType.Ice));
                    ShowChain(x, y, getSpriteFunc(TileType.Chain));
                }
            }
        }
        private void ShowIce(int x, int y, Sprite iceSprite)
        {
            ShowLayer(iceViews, x, y, iceSprite, dataModel.HasIce(x, y), "Ice", -1, 0.1f);
        }

        private void ShowChain(int x, int y, Sprite chainSprite)
        {
            ShowLayer(chainViews, x, y, chainSprite, dataModel.HasChain(x, y), "Chain", 2, -0.1f);
        }

        // One sprite per slot that fills the slot and is shown only where the layer is present
        private void ShowLayer(SpriteRenderer[,] views, int x, int y, Sprite sprite, bool present, string name, int order, float z)
        {
            SpriteRenderer view = views[x, y];

            if (view == null)
            {
                GameObject layerObject = new GameObject(name + " " + x + "," + y);
                layerObject.transform.SetParent(boardParent, false);
                layerObject.transform.position = new Vector3(x, y, z);

                view = layerObject.AddComponent<SpriteRenderer>();
                view.sortingOrder = order;
                views[x, y] = view;
            }

            view.sprite = sprite;
            view.enabled = sprite != null && present;

            // Sized to fill the slot whatever the sprite's own size
            if (sprite != null)
            {
                Vector3 size = sprite.bounds.size;
                view.transform.localScale = new Vector3(1f / size.x, 1f / size.y, 1f);
            }
        }

        public void CenterAndScaleCamera(int width, int height)
        {
            Camera mainCam = Camera.main;
            if (mainCam == null) return;


            float centerX = (width - 1) / 2f;
            float centerY = (height - 1) / 2f;

            mainCam.transform.position = new Vector3(centerX, centerY, -10f);

            // In slots, for both sides together. On a phone the width decides, so the board nearly fills it.
            const float sidePadding = 0.7f;
            const float topPadding = 2f;
            float screenAspect = (float)Screen.width / Screen.height;

            float requiredSizeX = (width + sidePadding) / (2f * screenAspect);
            float requiredSizeY = (height + topPadding) / 2f;

            mainCam.orthographicSize = Mathf.Max(requiredSizeX, requiredSizeY);
            FitBackground(mainCam);
        }

        public void SwapVisuals(Vector2Int posA, Vector2Int posB)
        {
            // Swapping the references in my visual grid so they physically cross paths
            TileView viewA = tileViews[posA.x, posA.y];
            TileView viewB = tileViews[posB.x, posB.y];

            tileViews[posA.x, posA.y] = viewB;
            tileViews[posB.x, posB.y] = viewA;

            // Telling them to move to their new grid slots
            tileViews[posA.x, posA.y].MoveToPosition(new Vector2(posA.x, posA.y));
            tileViews[posB.x, posB.y].MoveToPosition(new Vector2(posB.x, posB.y));
        }
    }
}