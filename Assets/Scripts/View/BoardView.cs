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
                foreach (SpriteRenderer oldIce in iceViews) Destroy(oldIce.gameObject);
            }

            dataModel = model;
            tileViews = new TileView[model.Width, model.Height];
            iceViews = new SpriteRenderer[model.Width, model.Height];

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

        // Stretches the backdrop over the camera's whole view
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
            background.transform.localScale = new Vector3(width * 1.1f / spriteSize.x, height * 1.1f / spriteSize.y, 1f);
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

        // Replaying the gravity pass: each surviving tile falls into the empty slot below it
        public void DropTiles(List<TileMove> moves)
        {
            foreach (TileMove move in moves)
            {
                TileView fallingView = tileViews[move.from.x, move.from.y];
                TileView emptyView = tileViews[move.to.x, move.to.y];

                tileViews[move.to.x, move.to.y] = fallingView;
                tileViews[move.from.x, move.from.y] = emptyView;

                // The empty view has no sprite, so it can jump to its new slot unnoticed
                emptyView.SnapToPosition(new Vector2(move.from.x, move.from.y));
                fallingView.DropToPosition(new Vector2(move.to.x, move.to.y));
            }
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

        // Newly spawned tiles start stacked above the board and fall into their slots
        public void DropNewTiles(List<PlacedTile> spawnedTiles, System.Func<TileType, Sprite> getSpriteFunc)
        {
            int[] stackedInColumn = new int[dataModel.Width];

            foreach (PlacedTile spawned in spawnedTiles)
            {
                Vector2Int slot = spawned.position;
                TileView view = tileViews[slot.x, slot.y];

                view.UpdateVisuals(spawned.type, getSpriteFunc(spawned.type));
                view.SnapToPosition(new Vector2(slot.x, dataModel.Height + stackedInColumn[slot.x]));
                view.DropToPosition(new Vector2(slot.x, slot.y));

                stackedInColumn[slot.x]++;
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
                }
            }
        }
        private void ShowIce(int x, int y, Sprite iceSprite)
        {
            SpriteRenderer iceView = iceViews[x, y];

            if (iceView == null)
            {
                GameObject iceObject = new GameObject("Ice " + x + "," + y);
                iceObject.transform.SetParent(boardParent, false);
                iceObject.transform.position = new Vector3(x, y, 0.1f);

                iceView = iceObject.AddComponent<SpriteRenderer>();
                iceView.sortingOrder = -1;
                iceViews[x, y] = iceView;
            }

            iceView.sprite = iceSprite;
            iceView.enabled = iceSprite != null && dataModel.HasIce(x, y);

            // Sized to fill the slot whatever the sprite's own size
            if (iceSprite != null)
            {
                Vector3 size = iceSprite.bounds.size;
                iceView.transform.localScale = new Vector3(1f / size.x, 1f / size.y, 1f);
            }
        }

        public void CenterAndScaleCamera(int width, int height)
        {
            Camera mainCam = Camera.main;
            if (mainCam == null) return;


            float centerX = (width - 1) / 2f;
            float centerY = (height - 1) / 2f;

            mainCam.transform.position = new Vector3(centerX, centerY, -10f);

            float padding = 2f; 
            float screenAspect = (float)Screen.width / Screen.height;

            float requiredSizeX = (width + padding) / (2f * screenAspect);
            float requiredSizeY = (height + padding) / 2f;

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