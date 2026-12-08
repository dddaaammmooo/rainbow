using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using RainbowIslands.Core;
using RainbowIslands.Rendering;
using RainbowIslands.Simulation;
using RainbowIslands.World;

namespace RainbowIslands;

public sealed class RainbowIslandsGame : Game
{
    public const int VirtualWidth = TileMap.ScreenWidth;   // 320
    public const int VirtualHeight = TileMap.ScreenHeight; // 224
    public const int WindowScale = 3;                      // 960x672

    private readonly GraphicsDeviceManager _graphics;
    private SpriteBatch _spriteBatch = null!;
    private RenderTarget2D _virtualTarget = null!;
    private Texture2D _pixel = null!;

    private AtlasRegistry _atlas = null!;
    private readonly TileMapRenderer _tileMapRenderer = new();
    private readonly EntityRenderer _entityRenderer = new();
    private readonly HudAndScreenRenderer _hudAndScreenRenderer = new();

    private readonly InputState _input = new();
    private readonly GameClock _clock = new();
    private GameSimulation _simulation = null!;

    /// <summary>
    /// Initializes the window at 3x arcade resolution with vertical sync enabled.
    /// </summary>
    public RainbowIslandsGame()
    {
        _graphics = new GraphicsDeviceManager(this)
        {
            PreferredBackBufferWidth = VirtualWidth * WindowScale,
            PreferredBackBufferHeight = VirtualHeight * WindowScale,
            SynchronizeWithVerticalRetrace = true,
        };
        Window.Title = "Rainbow Islands - Level 1";
        IsMouseVisible = true;
    }

    /// <summary>
    /// Allocates GPU resources, loads texture atlases, and initializes the simulation in attract mode.
    /// </summary>
    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);
        _virtualTarget = new RenderTarget2D(GraphicsDevice, VirtualWidth, VirtualHeight);

        _pixel = new Texture2D(GraphicsDevice, 1, 1);
        _pixel.SetData([Color.White]);

        string texturesDir = Path.Combine(AppContext.BaseDirectory, "Assets", "Textures");
        _atlas = AtlasRegistry.LoadContent(GraphicsDevice, texturesDir);

        _simulation = new GameSimulation(
            freePlay: true,
            initialMode: GameFlowMode.TitleAndAttract);
        _clock.Reset();
    }

    /// <summary>
    /// Polls keyboard input and advances the fixed-timestep simulation for each accumulated 60 Hz tick.
    /// </summary>
    protected override void Update(GameTime gameTime)
    {
        _input.Update();

        if (_input.ExitPressed)
            Exit();

        int ticks = _clock.ConsumeTicks(gameTime.ElapsedGameTime.TotalSeconds);
        if (ticks > 0)
        {
            InputSnapshot snapshot = _input.ToSnapshot();
            for (int t = 0; t < ticks; t++)
            {
                InputSnapshot tickInput = t == 0
                    ? snapshot
                    : snapshot with
                    {
                        JumpPressed = false,
                        RainbowPressed = false,
                        Start1Pressed = false,
                        Start2Pressed = false,
                        CoinPressed = false,
                        ContinuePressed = false
                    };

                _simulation.StepFrame(in tickInput);
            }
        }

        base.Update(gameTime);
    }

    /// <summary>
    /// Renders the scene to the 320x224 virtual target and blits it to the backbuffer with point filtering.
    /// </summary>
    protected override void Draw(GameTime gameTime)
    {
        // 1. Render crisp 320x224 arcade scene to virtual render target
        GraphicsDevice.SetRenderTarget(_virtualTarget);
        GraphicsDevice.Clear(Color.Black);

        // Background sky & parallax layer
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        _tileMapRenderer.DrawBackground(_spriteBatch, _pixel, _simulation);
        _spriteBatch.End();

        // Camera-transformed world tiles, entities, rising water, and world popups
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp, transformMatrix: _simulation.Camera.GetTransform());
        _tileMapRenderer.DrawWorld(_spriteBatch, _pixel, _simulation, _atlas.Font);
        _entityRenderer.DrawWorldEntities(_spriteBatch, _pixel, _atlas, _simulation);
        _tileMapRenderer.DrawWaterOverlay(_spriteBatch, _pixel, _simulation);
        _hudAndScreenRenderer.DrawWorldPopupsAndBanners(_spriteBatch, _atlas, _simulation);
        _spriteBatch.End();

        // Screen-space top arcade HUD & flow overlays
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        _hudAndScreenRenderer.DrawHudAndOverlays(_spriteBatch, _pixel, _atlas, _simulation);
        _spriteBatch.End();

        // 2. Blit scaled virtual target to backbuffer with pixel-perfect PointClamp (320x224 -> 960x672)
        GraphicsDevice.SetRenderTarget(null);

        GraphicsDevice.Clear(Color.Black);
        _spriteBatch.Begin(samplerState: SamplerState.PointClamp);
        _spriteBatch.Draw(
            _virtualTarget,
            new Rectangle(0, 0, GraphicsDevice.Viewport.Width, GraphicsDevice.Viewport.Height),
            Color.White);
        _spriteBatch.End();

        base.Draw(gameTime);
    }

    /// <summary>
    /// Releases renderers, atlases, render targets, and other unmanaged graphics resources.
    /// </summary>
    protected override void UnloadContent()
    {
        _hudAndScreenRenderer.Dispose();
        _tileMapRenderer.Dispose();
        _atlas.Dispose();
        _pixel.Dispose();
        _virtualTarget.Dispose();
        _spriteBatch.Dispose();
        base.UnloadContent();
    }
}
