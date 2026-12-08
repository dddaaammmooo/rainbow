using Microsoft.Xna.Framework;

namespace RainbowIslands.World;

/// <summary>
/// Collision classification for an 8x8 stage tile.
/// </summary>
public enum TileKind : byte
{
    Empty = 0,
    Solid = 1,
    OneWayPlatform = 2,
    Goal = 3,
}

/// <summary>
/// Logical collision kind and visual tile index for a single grid cell.
/// </summary>
public readonly record struct TileCell(TileKind Kind, int VisualTileIndex);

/// <summary>
/// Headless 8x8 tile grid for a stage (40 columns = 320 px wide).
/// Solid collision is encoded in bit 12: (rawTile &amp; 0x1000) != 0.
/// </summary>
public sealed partial class TileMap
{
    public const int CellSize = 8;
    public const int ScreenWidth = 320;
    public const int ScreenHeight = 224;
    public const ushort SolidBitMask = 0x1000;

    public int Width { get; }
    public int Height { get; }
    public int PixelWidth => Width * CellSize;
    public int PixelHeight => Height * CellSize;

    private readonly TileCell[,] _cells;
    private readonly ushort[,] _rawTiles;

    /// <summary>
    /// Allocates an empty tilemap of the specified width and height in 8x8 cells.
    /// </summary>
    public TileMap(int width, int height)
    {
        Width = width;
        Height = height;
        _cells = new TileCell[width, height];
        _rawTiles = new ushort[width, height];
    }

    /// <summary>
    /// Returns the raw 16-bit ROM tile word at the given cell, or 0 if out of bounds.
    /// </summary>
    public ushort GetRawTile(int col, int row)
    {
        if (col < 0 || col >= Width || row < 0 || row >= Height)
            return 0;
        return _rawTiles[col, row];
    }

    /// <summary>
    /// Stores a raw 16-bit ROM tile word and derives its solid collision flag and visual tile index.
    /// </summary>
    public void SetRawTile(int col, int row, ushort rawTile)
    {
        if (col < 0 || col >= Width || row < 0 || row >= Height)
            return;

        _rawTiles[col, row] = rawTile;
        bool hasSolidBit = (rawTile & SolidBitMask) != 0;
        _cells[col, row] = new TileCell(
            hasSolidBit ? TileKind.Solid : TileKind.Empty,
            rawTile & 0x3FFF);
    }

    /// <summary>
    /// Returns the logical TileCell at the given cell, treating out-of-bounds as solid.
    /// </summary>
    public TileCell Get(int x, int y)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            return new TileCell(TileKind.Solid, 0);
        return _cells[x, y];
    }

    /// <summary>
    /// Sets the logical collision kind and visual tile index for a cell within bounds.
    /// </summary>
    public void Set(int x, int y, TileKind kind, int visualTileIndex = 0)
    {
        if (x < 0 || x >= Width || y < 0 || y >= Height)
            return;
        _cells[x, y] = new TileCell(kind, visualTileIndex);
    }

    /// <summary>
    /// Returns true if the cell blocks movement (including left, right, and bottom map boundaries).
    /// </summary>
    public bool IsSolid(int col, int row)
    {
        if (col < 0 || col >= Width || row >= Height)
            return true;
        if (row < 0)
            return false;

        return (_rawTiles[col, row] & SolidBitMask) != 0 || _cells[col, row].Kind == TileKind.Solid;
    }

    /// <summary>
    /// Returns true if the cell can be landed on from above as a one-way platform.
    /// </summary>
    public bool IsOneWayPlatform(int col, int row)
    {
        if (col < 0 || col >= Width || row < 0 || row >= Height)
            return false;

        return _cells[col, row].Kind == TileKind.OneWayPlatform || (_rawTiles[col, row] & SolidBitMask) != 0;
    }

    /// <summary>
    /// Sweeps a falling entity's bottom edge between previousBottomY and nextBottomY
    /// to find the highest supportable tile top, if any.
    /// </summary>
    public float? FindFloorY(Rectangle bounds, float previousBottomY, float nextBottomY)
    {
        if (nextBottomY < previousBottomY)
            return null;

        int leftCol = Math.Clamp(bounds.Left / CellSize, 0, Width - 1);
        int rightCol = Math.Clamp(Math.Max(bounds.Left, bounds.Right - 1) / CellSize, 0, Width - 1);
        int startRow = Math.Clamp((int)MathF.Floor((previousBottomY - 1f) / CellSize), 0, Height - 1);
        int endRow = Math.Clamp((int)MathF.Floor(nextBottomY / CellSize), 0, Height - 1);

        for (int ty = startRow; ty <= endRow; ty++)
        {
            float tileTop = ty * CellSize;
            if (previousBottomY <= tileTop + 2f && nextBottomY >= tileTop)
            {
                for (int tx = leftCol; tx <= rightCol; tx++)
                {
                    if (IsSolid(tx, ty) || IsOneWayPlatform(tx, ty) || _cells[tx, ty].Kind == TileKind.Goal)
                        return tileTop;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Returns true if the tile containing the given world pixel coordinate is solid.
    /// </summary>
    public bool IsSolidAtPixel(float px, float py)
    {
        int tx = (int)MathF.Floor(px / CellSize);
        int ty = (int)MathF.Floor(py / CellSize);
        return IsSolid(tx, ty);
    }

    /// <summary>
    /// Checks whether a descending bounding box crossed a platform top and outputs the landing Y coordinate.
    /// </summary>
    public bool TryGetPlatformTop(Rectangle prevBounds, Rectangle nextBounds, out float landingY)
    {
        float? floor = FindFloorY(nextBounds, prevBounds.Bottom, nextBounds.Bottom);
        if (floor.HasValue)
        {
            landingY = floor.Value;
            return true;
        }

        landingY = 0f;
        return false;
    }
}
