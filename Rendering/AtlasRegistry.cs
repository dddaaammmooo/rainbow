using System.Buffers.Binary;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Xna.Framework.Graphics;
using RainbowIslands.Core;

namespace RainbowIslands.Rendering;

/// <summary>Defines a named sprite animation slice within an atlas entry.</summary>
public sealed class AtlasAnimationDef
{
    public int[] Rows { get; init; } = [];
    public int Start { get; init; }
    public int Count { get; init; }
}

/// <summary>Metadata for a single sprite sheet entry parsed from atlas.json.</summary>
public sealed class AtlasEntry
{
    public string Category { get; init; } = string.Empty;
    public string Key { get; init; } = string.Empty;
    public string File { get; init; } = string.Empty;
    public int CellWidth { get; init; }
    public int CellHeight { get; init; }
    public int? Cols { get; internal set; }
    public int? Rows { get; internal set; }
    public int? Frames { get; internal set; }
    public int? FirstAscii { get; init; }
    public IReadOnlyDictionary<string, AtlasAnimationDef>? Animations { get; init; }
    public int[]? PaletteSlots { get; init; }
    public int[]? ArcOrigin { get; init; }
    public int[][]? TrajectoryDxDy { get; init; }
    public int[]? FrameSequence { get; init; }
    public int[]? FrameSequenceRaw { get; init; }

    /// <summary>Resolves the column count from metadata or by dividing texture width by cell width.</summary>
    public int ResolveCols(int textureWidth) =>
        Cols ?? Math.Max(1, textureWidth / Math.Max(1, CellWidth));

    /// <summary>Resolves the row count from metadata or by dividing texture height by cell height.</summary>
    public int ResolveRows(int textureHeight) =>
        Rows ?? Math.Max(1, textureHeight / Math.Max(1, CellHeight));

    /// <summary>Resolves the total frame count from metadata or the product of columns and rows.</summary>
    public int ResolveFrames(int textureWidth, int textureHeight) =>
        Frames ?? (ResolveCols(textureWidth) * ResolveRows(textureHeight));
}

/// <summary>
/// Headless parser for Assets/Textures/atlas.json using System.Text.Json,
/// allowing tests to verify atlas keys and texture files without a GPU context.
/// </summary>
public sealed class AtlasManifest
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = false,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public IReadOnlyDictionary<string, AtlasEntry> Player { get; }
    public IReadOnlyDictionary<string, AtlasEntry> Rainbows { get; }
    public IReadOnlyDictionary<string, AtlasEntry> Items { get; }
    public IReadOnlyDictionary<string, AtlasEntry> Hud { get; }
    public IReadOnlyDictionary<string, AtlasEntry> Enemies { get; }
    public IReadOnlyDictionary<string, AtlasEntry> Bosses { get; }
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, AtlasEntry>> Categories { get; }

    /// <summary>Initializes an immutable manifest from parsed category dictionaries.</summary>
    private AtlasManifest(
        Dictionary<string, AtlasEntry> player,
        Dictionary<string, AtlasEntry> rainbows,
        Dictionary<string, AtlasEntry> items,
        Dictionary<string, AtlasEntry> hud,
        Dictionary<string, AtlasEntry> enemies,
        Dictionary<string, AtlasEntry> bosses)
    {
        Player = player;
        Rainbows = rainbows;
        Items = items;
        Hud = hud;
        Enemies = enemies;
        Bosses = bosses;
        Categories = new Dictionary<string, IReadOnlyDictionary<string, AtlasEntry>>(StringComparer.Ordinal)
        {
            ["player"] = Player,
            ["rainbows"] = Rainbows,
            ["items"] = Items,
            ["hud"] = Hud,
            ["enemies"] = Enemies,
            ["bosses"] = Bosses
        };
    }

    /// <summary>Loads and parses an atlas.json file from disk.</summary>
    public static AtlasManifest LoadFromFile(string atlasJsonPath)
    {
        string json = File.ReadAllText(atlasJsonPath);
        string? texturesDir = Path.GetDirectoryName(atlasJsonPath);
        return ParseJson(json, texturesDir);
    }

    /// <summary>Parses raw atlas.json text into an AtlasManifest, optionally inferring dimensions from PNG headers.</summary>
    public static AtlasManifest ParseJson(string json, string? texturesDir = null)
    {
        var raw = JsonSerializer.Deserialize<AtlasRootDto>(json, JsonOptions)
            ?? throw new InvalidDataException("Failed to deserialize atlas.json.");

        var player = ConvertCategory("player", raw.Player, texturesDir);
        var rainbows = ConvertCategory("rainbows", raw.Rainbows, texturesDir);
        var items = ConvertCategory("items", raw.Items, texturesDir);
        var hud = ConvertCategory("hud", raw.Hud, texturesDir);
        var enemies = ConvertCategory("enemies", raw.Enemies, texturesDir);
        var bosses = ConvertCategory("bosses", raw.Bosses, texturesDir);

        return new AtlasManifest(player, rainbows, items, hud, enemies, bosses);
    }

    /// <summary>Enumerates every AtlasEntry across all categories.</summary>
    public IEnumerable<AtlasEntry> AllEntries()
    {
        foreach (var e in Player.Values) yield return e;
        foreach (var e in Rainbows.Values) yield return e;
        foreach (var e in Items.Values) yield return e;
        foreach (var e in Hud.Values) yield return e;
        foreach (var e in Enemies.Values) yield return e;
        foreach (var e in Bosses.Values) yield return e;
    }

    /// <summary>Reads the pixel width and height from a PNG file's IHDR header without decoding the image.</summary>
    public static bool TryReadPngDimensions(string pngPath, out int width, out int height)
    {
        width = 0;
        height = 0;
        if (!File.Exists(pngPath))
            return false;

        Span<byte> header = stackalloc byte[24];
        using FileStream fs = File.OpenRead(pngPath);
        if (fs.Read(header) < 24)
            return false;

        // PNG signature: 89 50 4E 47 0D 0A 1A 0A
        if (header[0] != 0x89 || header[1] != 0x50 || header[2] != 0x4E || header[3] != 0x47)
            return false;

        width = BinaryPrimitives.ReadInt32BigEndian(header.Slice(16, 4));
        height = BinaryPrimitives.ReadInt32BigEndian(header.Slice(20, 4));
        return width > 0 && height > 0;
    }

    /// <summary>Converts a deserialized JSON category dictionary into validated AtlasEntry instances.</summary>
    private static Dictionary<string, AtlasEntry> ConvertCategory(
        string categoryName,
        Dictionary<string, AtlasEntryDto>? source,
        string? texturesDir)
    {
        var result = new Dictionary<string, AtlasEntry>(StringComparer.Ordinal);
        if (source is null)
            return result;

        foreach (var (key, dto) in source)
        {
            if (dto.Cell is null || dto.Cell.Length < 2)
                throw new InvalidDataException($"Atlas entry '{categoryName}/{key}' is missing a valid [width, height] cell.");

            Dictionary<string, AtlasAnimationDef>? animations = null;
            if (dto.Animations is not null)
            {
                animations = new Dictionary<string, AtlasAnimationDef>(StringComparer.Ordinal);
                foreach (var (animName, animDto) in dto.Animations)
                {
                    animations[animName] = new AtlasAnimationDef
                    {
                        Rows = ParseRowIndices(animDto.Row),
                        Start = animDto.Start,
                        Count = animDto.Count
                    };
                }
            }

            var entry = new AtlasEntry
            {
                Category = categoryName,
                Key = key,
                File = dto.File ?? throw new InvalidDataException($"Atlas entry '{categoryName}/{key}' is missing 'file'."),
                CellWidth = dto.Cell[0],
                CellHeight = dto.Cell[1],
                Cols = dto.Cols,
                Rows = dto.Rows,
                Frames = dto.Frames,
                FirstAscii = dto.FirstAscii,
                Animations = animations,
                PaletteSlots = dto.PaletteSlots,
                ArcOrigin = dto.ArcOrigin,
                TrajectoryDxDy = dto.TrajectoryDxDy,
                FrameSequence = dto.FrameSequence,
                FrameSequenceRaw = dto.FrameSequenceRaw
            };

            if ((!entry.Cols.HasValue || !entry.Rows.HasValue || !entry.Frames.HasValue) &&
                !string.IsNullOrEmpty(texturesDir))
            {
                string pngPath = Path.Combine(texturesDir, entry.File);
                if (TryReadPngDimensions(pngPath, out int pngW, out int pngH))
                {
                    entry.Cols ??= entry.ResolveCols(pngW);
                    entry.Rows ??= entry.ResolveRows(pngH);
                    entry.Frames ??= entry.ResolveFrames(pngW, pngH);
                }
            }

            result[key] = entry;
        }

        return result;
    }

    /// <summary>Parses a JSON row field that may be either a single integer or an array of row indices.</summary>
    private static int[] ParseRowIndices(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Number)
            return [element.GetInt32()];

        if (element.ValueKind == JsonValueKind.Array)
        {
            var list = new List<int>();
            foreach (var item in element.EnumerateArray())
            {
                if (item.ValueKind == JsonValueKind.Number)
                    list.Add(item.GetInt32());
            }
            return list.ToArray();
        }

        return [];
    }

    /// <summary>JSON DTO representing the root object of atlas.json.</summary>
    private sealed class AtlasRootDto
    {
        [JsonPropertyName("player")]
        public Dictionary<string, AtlasEntryDto>? Player { get; set; }

        [JsonPropertyName("rainbows")]
        public Dictionary<string, AtlasEntryDto>? Rainbows { get; set; }

        [JsonPropertyName("items")]
        public Dictionary<string, AtlasEntryDto>? Items { get; set; }

        [JsonPropertyName("hud")]
        public Dictionary<string, AtlasEntryDto>? Hud { get; set; }

        [JsonPropertyName("enemies")]
        public Dictionary<string, AtlasEntryDto>? Enemies { get; set; }

        [JsonPropertyName("bosses")]
        public Dictionary<string, AtlasEntryDto>? Bosses { get; set; }
    }

    /// <summary>JSON DTO representing a single sprite sheet entry in atlas.json.</summary>
    private sealed class AtlasEntryDto
    {
        [JsonPropertyName("file")]
        public string? File { get; set; }

        [JsonPropertyName("cell")]
        public int[]? Cell { get; set; }

        [JsonPropertyName("cols")]
        public int? Cols { get; set; }

        [JsonPropertyName("rows")]
        public int? Rows { get; set; }

        [JsonPropertyName("frames")]
        public int? Frames { get; set; }

        [JsonPropertyName("first_ascii")]
        public int? FirstAscii { get; set; }

        [JsonPropertyName("animations")]
        public Dictionary<string, AtlasAnimationDto>? Animations { get; set; }

        [JsonPropertyName("palette_slots")]
        public int[]? PaletteSlots { get; set; }

        [JsonPropertyName("arc_origin")]
        public int[]? ArcOrigin { get; set; }

        [JsonPropertyName("trajectory_dxdy")]
        public int[][]? TrajectoryDxDy { get; set; }

        [JsonPropertyName("frame_sequence")]
        public int[]? FrameSequence { get; set; }

        [JsonPropertyName("frame_sequence_raw")]
        public int[]? FrameSequenceRaw { get; set; }
    }

    /// <summary>JSON DTO representing an animation definition within an atlas entry.</summary>
    private sealed class AtlasAnimationDto
    {
        [JsonPropertyName("row")]
        public JsonElement Row { get; set; }

        [JsonPropertyName("start")]
        public int Start { get; set; }

        [JsonPropertyName("count")]
        public int Count { get; set; }
    }
}

/// <summary>
/// Loads and owns all GPU SpriteSheets described in Assets/Textures/atlas.json.
/// </summary>
public sealed class AtlasRegistry : IDisposable
{
    public AtlasManifest Manifest { get; }

    public IReadOnlyDictionary<string, SpriteSheet> Player => _player;
    public IReadOnlyDictionary<string, SpriteSheet> Rainbows => _rainbows;
    public IReadOnlyDictionary<string, SpriteSheet> Items => _items;
    public IReadOnlyDictionary<string, SpriteSheet> Hud => _hud;
    public IReadOnlyDictionary<string, SpriteSheet> Enemies => _enemies;
    public IReadOnlyDictionary<string, SpriteSheet> Bosses => _bosses;

    public BitmapFont Font { get; private set; } = null!;

    private readonly Dictionary<string, SpriteSheet> _player = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpriteSheet> _rainbows = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpriteSheet> _items = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpriteSheet> _hud = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpriteSheet> _enemies = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpriteSheet> _bosses = new(StringComparer.Ordinal);
    private readonly List<SpriteSheet> _allSheets = [];
    private bool _disposed;

    /// <summary>Creates an empty registry bound to the given manifest.</summary>
    public AtlasRegistry(AtlasManifest manifest)
    {
        Manifest = manifest;
    }

    /// <summary>Loads atlas.json and all referenced PNG sprite sheets from the textures directory.</summary>
    public static AtlasRegistry LoadContent(GraphicsDevice device, string texturesDir)
    {
        string atlasPath = Path.Combine(texturesDir, "atlas.json");
        AtlasManifest manifest = AtlasManifest.LoadFromFile(atlasPath);
        var registry = new AtlasRegistry(manifest);
        registry.LoadAllSheets(device, texturesDir);
        return registry;
    }

    /// <summary>Loads every category of sprite sheets and initializes the HUD bitmap font.</summary>
    private void LoadAllSheets(GraphicsDevice device, string texturesDir)
    {
        LoadCategory(device, texturesDir, Manifest.Player, _player);
        LoadCategory(device, texturesDir, Manifest.Rainbows, _rainbows);
        LoadCategory(device, texturesDir, Manifest.Items, _items);
        LoadCategory(device, texturesDir, Manifest.Hud, _hud);
        LoadCategory(device, texturesDir, Manifest.Enemies, _enemies);
        LoadCategory(device, texturesDir, Manifest.Bosses, _bosses);

        if (!_hud.TryGetValue("font", out SpriteSheet? fontSheet))
            throw new InvalidDataException("atlas.json is missing required 'hud.font' entry.");

        int firstAscii = Manifest.Hud["font"].FirstAscii ?? 32;
        Font = new BitmapFont(fontSheet, firstAscii);
    }

    /// <summary>Loads all PNG textures for a single manifest category into SpriteSheet instances.</summary>
    private void LoadCategory(
        GraphicsDevice device,
        string texturesDir,
        IReadOnlyDictionary<string, AtlasEntry> entries,
        Dictionary<string, SpriteSheet> target)
    {
        foreach (var (key, entry) in entries)
        {
            string fullPath = Path.Combine(texturesDir, entry.File);
            using var stream = File.OpenRead(fullPath);
            var texture = Texture2D.FromStream(device, stream);

            // Small score popups were pre-rendered with #F7F7F7 instead of a 1px black outline; restore black.
            if (key == "score_popups")
                RemapWhiteOutlineToBlack(texture);

            int cols = entry.ResolveCols(texture.Width);
            int rows = entry.ResolveRows(texture.Height);
            int frames = entry.ResolveFrames(texture.Width, texture.Height);

            var sheet = new SpriteSheet(
                texture,
                entry.CellWidth,
                entry.CellHeight,
                cols,
                rows,
                frames,
                margin: 0,
                firstAscii: entry.FirstAscii);

            target[key] = sheet;
            _allSheets.Add(sheet);
        }
    }

    /// <summary>Looks up a player sprite sheet by key.</summary>
    public SpriteSheet? GetPlayer(string key) => _player.GetValueOrDefault(key);
    /// <summary>Looks up a rainbow sprite sheet by key.</summary>
    public SpriteSheet? GetRainbow(string key) => _rainbows.GetValueOrDefault(key);
    /// <summary>Looks up an item sprite sheet by key.</summary>
    public SpriteSheet? GetItem(string key) => _items.GetValueOrDefault(key);
    /// <summary>Looks up a HUD sprite sheet by key.</summary>
    public SpriteSheet? GetHud(string key) => _hud.GetValueOrDefault(key);
    /// <summary>Looks up an enemy sprite sheet by key.</summary>
    public SpriteSheet? GetEnemy(string key) => _enemies.GetValueOrDefault(key);
    /// <summary>Looks up a boss sprite sheet by key.</summary>
    public SpriteSheet? GetBoss(string key) => _bosses.GetValueOrDefault(key);

    /// <summary>Searches all categories in priority order for a sprite sheet matching the given key.</summary>
    public bool TryGetAny(string key, out SpriteSheet? sheet)
    {
        if (_enemies.TryGetValue(key, out sheet)) return true;
        if (_bosses.TryGetValue(key, out sheet)) return true;
        if (_items.TryGetValue(key, out sheet)) return true;
        if (_player.TryGetValue(key, out sheet)) return true;
        if (_rainbows.TryGetValue(key, out sheet)) return true;
        if (_hud.TryGetValue(key, out sheet)) return true;
        sheet = null;
        return false;
    }

    /// <summary>Replaces near-white outline pixels in a texture with solid black while preserving alpha.</summary>
    private static void RemapWhiteOutlineToBlack(Texture2D texture)
    {
        var pixels = new Microsoft.Xna.Framework.Color[texture.Width * texture.Height];
        texture.GetData(pixels);
        for (int i = 0; i < pixels.Length; i++)
        {
            var p = pixels[i];
            if (p.A > 0 && p.R >= 240 && p.G >= 240 && p.B >= 240)
                pixels[i] = new Microsoft.Xna.Framework.Color((byte)0, (byte)0, (byte)0, p.A);
        }
        texture.SetData(pixels);
    }

    /// <summary>Disposes all loaded GPU sprite sheet textures.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (var sheet in _allSheets)
            sheet.Dispose();
        _allSheets.Clear();
    }
}
