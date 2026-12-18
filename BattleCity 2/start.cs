using System.Xml.Linq;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace BattleCity;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        using var game = new BattleCityGame();
        game.Run();
    }
}

public class BattleCityGame : Game
{
    private const int TileSize = 24;
    private const int Columns = 26;
    private const int Rows = 26;

    private readonly GraphicsDeviceManager graphics;
    private SpriteBatch spriteBatch = null!;
    private Texture2D pixel = null!;

    private readonly Random random = new();
    private Tile[,] map = new Tile[Rows, Columns];
    private readonly List<Tank> enemies = new();
    private readonly List<Bullet> bullets = new();
    private readonly List<Particle> particles = new();

    private Tank player = null!;
    private Tank? secondPlayer;
    private string[] mapFiles = Array.Empty<string>();
    private KeyboardState previousKeyboard;
    private GameState state = GameState.Ready;
    private MenuOption selectedMenuOption = MenuOption.Players;
    private Difficulty difficulty = Difficulty.Normal;
    private float enemySpawnTimer;
    private float elapsed;
    private int score;
    private int lives = 3;
    private int wave = 1;
    private int selectedMapIndex;
    private bool baseDestroyed;
    private bool twoPlayerMode;

    private Point baseTile = new(13, 24);

    private enum Tile
    {
        Empty,
        Brick,
        Steel,
        Water,
        Bush
    }

    private enum Direction
    {
        Up,
        Down,
        Left,
        Right
    }

    private enum GameState
    {
        Ready,
        Playing,
        GameOver
    }

    private enum MenuOption
    {
        Players,
        Map,
        Difficulty
    }

    private enum Difficulty
    {
        Easy,
        Normal,
        Hard
    }

    private sealed class Tank
    {
        public float X;
        public float Y;
        public int Size = 44;
        public float Speed;
        public float Cooldown;
        public float Invulnerable;
        public float ChangeTimer;
        public int Hp = 1;
        public bool Strong;
        public Direction Direction = Direction.Up;
    }

    private sealed class Bullet
    {
        public float X;
        public float Y;
        public float Dx;
        public float Dy;
        public int Size;
        public float Speed;
        public bool FromPlayer;
    }

    private sealed class Particle
    {
        public float X;
        public float Y;
        public float Dx;
        public float Dy;
        public float Life;
        public Color Color;
    }

    public BattleCityGame()
    {
        graphics = new GraphicsDeviceManager(this);
        Content.RootDirectory = "Content";
        IsMouseVisible = true;
    }

    protected override void Initialize()
    {
        graphics.PreferredBackBufferWidth = Columns * TileSize;
        graphics.PreferredBackBufferHeight = Rows * TileSize;
        graphics.ApplyChanges();
        Window.Title = "BattleCity";
        LoadMaps();
        ResetGame();
        base.Initialize();
    }

    protected override void LoadContent()
    {
        spriteBatch = new SpriteBatch(GraphicsDevice);
        pixel = new Texture2D(GraphicsDevice, 1, 1);
        pixel.SetData(new[] { Color.White });
    }

    private void ResetGame()
    {
        CreateMap();
        ResetPlayer();
        if (twoPlayerMode)
            ResetSecondPlayer();
        else
            secondPlayer = null;
        enemies.Clear();
        bullets.Clear();
        particles.Clear();
        score = 0;
        lives = 3;
        wave = 1;
        baseDestroyed = false;
        state = GameState.Ready;
        enemySpawnTimer = 0;
        elapsed = 0;
        for (int i = 0; i < 3; i++)
            SpawnEnemy();
    }

    private void CreateMap()
    {
        string mapPath = mapFiles[selectedMapIndex];
        XElement root = XDocument.Load(mapPath).Root
            ?? throw new InvalidDataException($"Map file '{mapPath}' is empty.");
        if (root.Name.LocalName != "map" ||
            (string?)root.Attribute("orientation") != "orthogonal" ||
            ReadIntAttribute(root, "width", mapPath) != Columns ||
            ReadIntAttribute(root, "height", mapPath) != Rows ||
            ReadIntAttribute(root, "tilewidth", mapPath) != TileSize ||
            ReadIntAttribute(root, "tileheight", mapPath) != TileSize)
        {
            throw new InvalidDataException(
                $"Map '{Path.GetFileName(mapPath)}' must be an orthogonal {Columns}x{Rows} map with {TileSize}x{TileSize} tiles.");
        }

        XElement[] tilesets = root.Elements()
            .Where(element => element.Name.LocalName == "tileset")
            .ToArray();
        if (tilesets.Length != 1)
            throw new InvalidDataException(
                $"Map '{Path.GetFileName(mapPath)}' must use the BattleCity tileset only.");

        int firstGid = ReadIntAttribute(tilesets[0], "firstgid", mapPath);
        if (firstGid < 1)
            throw new InvalidDataException($"Map '{Path.GetFileName(mapPath)}' has an invalid tileset.");

        XElement? terrainLayer = root.Elements().FirstOrDefault(element =>
            element.Name.LocalName == "layer" &&
            (string?)element.Attribute("name") == "Terrain");
        if (terrainLayer is null)
            throw new InvalidDataException(
                $"Map '{Path.GetFileName(mapPath)}' must contain a tile layer named 'Terrain'.");

        if (ReadIntAttribute(terrainLayer, "width", mapPath) != Columns ||
            ReadIntAttribute(terrainLayer, "height", mapPath) != Rows)
        {
            throw new InvalidDataException(
                $"Terrain layer in '{Path.GetFileName(mapPath)}' must be {Columns}x{Rows}.");
        }

        XElement? data = terrainLayer.Elements()
            .FirstOrDefault(element => element.Name.LocalName == "data");
        if (data is null)
            throw new InvalidDataException(
                $"Terrain layer in '{Path.GetFileName(mapPath)}' has no tile data.");
        if (data.Attribute("compression") is not null)
            throw new InvalidDataException(
                $"Compressed Tiled maps are not supported: '{Path.GetFileName(mapPath)}'.");

        List<uint> gids = new(Rows * Columns);
        string encoding = (string?)data.Attribute("encoding") ?? string.Empty;
        if (encoding == "csv")
        {
            foreach (string value in data.Value.Split(
                new[] { ',', '\r', '\n' },
                StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
            {
                if (!uint.TryParse(value, out uint gid))
                    throw new InvalidDataException(
                        $"Invalid tile ID '{value}' in '{Path.GetFileName(mapPath)}'.");
                gids.Add(gid);
            }
        }
        else if (encoding.Length == 0)
        {
            foreach (XElement tile in data.Elements()
                .Where(element => element.Name.LocalName == "tile"))
            {
                string? value = (string?)tile.Attribute("gid");
                if (!uint.TryParse(value, out uint gid))
                    throw new InvalidDataException(
                        $"Invalid tile ID in '{Path.GetFileName(mapPath)}'.");
                gids.Add(gid);
            }
        }
        else
        {
            throw new InvalidDataException(
                $"Map '{Path.GetFileName(mapPath)}' must use CSV or XML tile data.");
        }

        if (gids.Count != Rows * Columns)
            throw new InvalidDataException(
                $"Terrain layer in '{Path.GetFileName(mapPath)}' must contain exactly {Rows * Columns} tiles.");

        Tile[,] loadedMap = new Tile[Rows, Columns];
        Point? loadedBaseTile = null;
        int gidIndex = 0;
        for (int y = 0; y < Rows; y++)
        {
            for (int x = 0; x < Columns; x++)
            {
                loadedMap[y, x] = GetTileFromGid(
                    gids[gidIndex++], firstGid, x, y, ref loadedBaseTile, mapPath);
            }
        }

        if (loadedBaseTile is null)
            throw new InvalidDataException(
                $"Map '{Path.GetFileName(mapPath)}' must contain one base tile.");

        map = loadedMap;
        baseTile = loadedBaseTile.Value;
    }

    private void LoadMaps()
    {
        string mapsDirectory = Path.Combine(AppContext.BaseDirectory, "Maps");
        if (!Directory.Exists(mapsDirectory))
            throw new DirectoryNotFoundException($"Maps directory not found: '{mapsDirectory}'.");

        mapFiles = Directory.GetFiles(mapsDirectory, "*.tmx")
            .OrderBy(path => Path.GetFileName(path), StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (mapFiles.Length == 0)
            throw new FileNotFoundException($"No Tiled maps (.tmx) found in '{mapsDirectory}'.");

        selectedMapIndex = Array.FindIndex(mapFiles, path =>
            string.Equals(Path.GetFileName(path), "Default.tmx",
                StringComparison.OrdinalIgnoreCase));
        if (selectedMapIndex < 0)
            selectedMapIndex = 0;
    }

    private static int ReadIntAttribute(XElement element, string name, string mapPath)
    {
        string? value = (string?)element.Attribute(name);
        if (!int.TryParse(value, out int result))
            throw new InvalidDataException(
                $"Map '{Path.GetFileName(mapPath)}' has an invalid '{name}' attribute.");
        return result;
    }

    private static Tile GetTileFromGid(
        uint encodedGid,
        int firstGid,
        int x,
        int y,
        ref Point? basePosition,
        string mapPath)
    {
        uint gid = encodedGid & 0x1FFFFFFF;
        if (gid == 0)
            return Tile.Empty;

        uint firstTileGid = (uint)firstGid;
        if (gid < firstTileGid || gid >= firstTileGid + 5)
            throw new InvalidDataException(
                $"Unsupported tile ID {gid} at row {y + 1}, column {x + 1} in '{Path.GetFileName(mapPath)}'.");

        return (gid - firstTileGid) switch
        {
            0 => Tile.Brick,
            1 => Tile.Steel,
            2 => Tile.Water,
            3 => Tile.Bush,
            4 => SetBaseTile(x, y, ref basePosition, mapPath),
            _ => throw new InvalidDataException(
                $"Unsupported tile ID {gid} in '{Path.GetFileName(mapPath)}'.")
        };
    }

    private static Tile SetBaseTile(int x, int y, ref Point? basePosition, string mapPath)
    {
        if (basePosition is not null)
            throw new InvalidDataException(
                $"Map '{Path.GetFileName(mapPath)}' must contain only one base tile.");

        basePosition = new Point(x, y);
        return Tile.Empty;
    }

    private void ResetPlayer()
    {
        player = new Tank
        {
            X = 10 * TileSize,
            Y = 24 * TileSize,
            Speed = 130,
            Direction = Direction.Up,
            Invulnerable = 2
        };
    }

    private void ResetSecondPlayer()
    {
        secondPlayer = new Tank
        {
            X = 15 * TileSize,
            Y = 24 * TileSize,
            Speed = 130,
            Direction = Direction.Up,
            Invulnerable = 2
        };
    }

    private int EnemyCountLimit => difficulty switch
    {
        Difficulty.Easy => 4 + Math.Min(wave, 1),
        Difficulty.Normal => 4 + Math.Min(wave, 2),
        Difficulty.Hard => 5 + Math.Min(wave, 2),
        _ => throw new InvalidOperationException("Unknown difficulty.")
    };

    private int EnemySpawnTarget => difficulty switch
    {
        Difficulty.Easy => 3,
        Difficulty.Normal => 4,
        Difficulty.Hard => 5,
        _ => throw new InvalidOperationException("Unknown difficulty.")
    };

    private float EnemySpawnInterval => difficulty switch
    {
        Difficulty.Easy => 3.5f,
        Difficulty.Normal => 2.5f,
        Difficulty.Hard => 1.7f,
        _ => throw new InvalidOperationException("Unknown difficulty.")
    };

    private float EnemySpeedMultiplier => difficulty switch
    {
        Difficulty.Easy => 0.75f,
        Difficulty.Normal => 1,
        Difficulty.Hard => 1.3f,
        _ => throw new InvalidOperationException("Unknown difficulty.")
    };

    private float GetEnemyInitialCooldown() => difficulty switch
    {
        Difficulty.Easy => 1 + (float)random.NextDouble() * 1.5f,
        Difficulty.Normal => 0.5f + (float)random.NextDouble(),
        Difficulty.Hard => 0.25f + (float)random.NextDouble() * 0.75f,
        _ => throw new InvalidOperationException("Unknown difficulty.")
    };

    private float GetEnemyFireCooldown() => difficulty switch
    {
        Difficulty.Easy => 1.8f + (float)random.NextDouble(),
        Difficulty.Normal => 1.1f + (float)random.NextDouble(),
        Difficulty.Hard => 0.6f + (float)random.NextDouble() * 0.7f,
        _ => throw new InvalidOperationException("Unknown difficulty.")
    };

    private void SpawnEnemy()
    {
        if (enemies.Count >= EnemyCountLimit)
            return;

        int[] spawnColumns = { 1, 12, 23 };
        int column = spawnColumns[random.Next(spawnColumns.Length)];
        bool strong = wave > 1 && random.NextDouble() < 0.25;

        enemies.Add(new Tank
        {
            X = column * TileSize + 2,
            Y = TileSize + 4,
            Speed = (strong ? 62 : 78) * EnemySpeedMultiplier,
            Cooldown = GetEnemyInitialCooldown(),
            ChangeTimer = (float)random.NextDouble() * 2,
            Direction = Direction.Down,
            Hp = strong ? 2 : 1,
            Strong = strong
        });
    }

    protected override void Update(GameTime gameTime)
    {
        float dt = (float)gameTime.ElapsedGameTime.TotalSeconds;
        elapsed += dt;

        KeyboardState keyboard = Keyboard.GetState();
        UpdateMenu(keyboard);

        if (IsKeyPressed(keyboard, Keys.Enter))
        {
            if (state is GameState.Ready or GameState.GameOver)
                ResetGame();
            state = GameState.Playing;
        }

        previousKeyboard = keyboard;

        if (state == GameState.Playing)
        {
            UpdatePlayer(keyboard, dt);
            UpdateEnemies(dt);
            UpdateBullets(dt);
            UpdateParticles(dt);

            if (enemies.Count == 0 && !bullets.Any(bullet => !bullet.FromPlayer))
            {
                wave++;
                for (int i = 0; i < 3; i++)
                    SpawnEnemy();
            }
        }
        else
        {
            UpdateParticles(dt);
        }

        base.Update(gameTime);
    }

    private void UpdateMenu(KeyboardState keyboard)
    {
        if (state != GameState.Ready)
            return;

        if (IsKeyPressed(keyboard, Keys.Up))
            selectedMenuOption = (MenuOption)(((int)selectedMenuOption + 2) % 3);
        else if (IsKeyPressed(keyboard, Keys.Down))
            selectedMenuOption = (MenuOption)(((int)selectedMenuOption + 1) % 3);

        if (IsKeyPressed(keyboard, Keys.Left))
            ChangeMenuOption(-1);
        else if (IsKeyPressed(keyboard, Keys.Right))
            ChangeMenuOption(1);
    }

    private bool IsKeyPressed(KeyboardState keyboard, Keys key) =>
        keyboard.IsKeyDown(key) && previousKeyboard.IsKeyUp(key);

    private void ChangeMenuOption(int direction)
    {
        switch (selectedMenuOption)
        {
            case MenuOption.Players:
                twoPlayerMode = !twoPlayerMode;
                break;
            case MenuOption.Map:
                selectedMapIndex = (selectedMapIndex + direction + mapFiles.Length) %
                    mapFiles.Length;
                break;
            case MenuOption.Difficulty:
                difficulty = (Difficulty)(((int)difficulty + direction + 3) % 3);
                break;
        }
    }

    private void UpdatePlayer(KeyboardState keyboard, float dt)
    {
        UpdateHumanTank(player, keyboard, dt, useWasd: true,
            useArrows: !twoPlayerMode, Keys.Space);

        if (secondPlayer is Tank second)
            UpdateHumanTank(second, keyboard, dt, useWasd: false,
                useArrows: true, Keys.RightControl);
    }

    private void UpdateHumanTank(
        Tank tank,
        KeyboardState keyboard,
        float dt,
        bool useWasd,
        bool useArrows,
        Keys shootKey)
    {
        if ((useArrows && keyboard.IsKeyDown(Keys.Up)) ||
            (useWasd && keyboard.IsKeyDown(Keys.W)))
        {
            tank.Direction = Direction.Up;
            MoveTank(tank, 0, -1, dt);
        }
        else if ((useArrows && keyboard.IsKeyDown(Keys.Down)) ||
                 (useWasd && keyboard.IsKeyDown(Keys.S)))
        {
            tank.Direction = Direction.Down;
            MoveTank(tank, 0, 1, dt);
        }
        else if ((useArrows && keyboard.IsKeyDown(Keys.Left)) ||
                 (useWasd && keyboard.IsKeyDown(Keys.A)))
        {
            tank.Direction = Direction.Left;
            MoveTank(tank, -1, 0, dt);
        }
        else if ((useArrows && keyboard.IsKeyDown(Keys.Right)) ||
                 (useWasd && keyboard.IsKeyDown(Keys.D)))
        {
            tank.Direction = Direction.Right;
            MoveTank(tank, 1, 0, dt);
        }

        if (keyboard.IsKeyDown(shootKey))
            Shoot(tank, true);

        tank.Cooldown = Math.Max(0, tank.Cooldown - dt);
        tank.Invulnerable = Math.Max(0, tank.Invulnerable - dt);
    }

    private void UpdateEnemies(float dt)
    {
        enemySpawnTimer -= dt;
        if (enemySpawnTimer <= 0 && enemies.Count < EnemySpawnTarget)
        {
            SpawnEnemy();
            enemySpawnTimer = EnemySpawnInterval;
        }

        foreach (Tank enemy in enemies)
        {
            enemy.Cooldown -= dt;
            enemy.ChangeTimer -= dt;

            if (enemy.ChangeTimer <= 0)
            {
                Direction[] options =
                {
                    Direction.Up, Direction.Down,
                    Direction.Left, Direction.Right
                };
                enemy.Direction = options[random.Next(options.Length)];
                enemy.ChangeTimer = 1 + (float)random.NextDouble() * 2;
            }

            Vector2 movement = GetMovement(enemy.Direction);
            MoveTank(enemy, movement.X, movement.Y, dt);
            if (enemy.Cooldown <= 0)
                Shoot(enemy, false);
        }
    }

    private static Vector2 GetMovement(Direction direction) => direction switch
    {
        Direction.Up => new Vector2(0, -1),
        Direction.Down => new Vector2(0, 1),
        Direction.Left => new Vector2(-1, 0),
        Direction.Right => new Vector2(1, 0),
        _ => Vector2.Zero
    };

    private void MoveTank(Tank tank, float dx, float dy, float dt)
    {
        float distance = tank.Speed * dt;
        float nx = tank.X + dx * distance;
        float ny = tank.Y + dy * distance;

        if (!SolidAtRectangle(nx, tank.Y, tank.Size) &&
            !OverlapsOtherPlayer(nx, tank.Y, tank))
            tank.X = nx;
        if (!SolidAtRectangle(tank.X, ny, tank.Size) &&
            !OverlapsOtherPlayer(tank.X, ny, tank))
            tank.Y = ny;

        tank.X = Math.Clamp(tank.X, 2, Columns * TileSize - tank.Size - 2);
        tank.Y = Math.Clamp(tank.Y, 2, Rows * TileSize - tank.Size - 2);
    }

    private bool OverlapsOtherPlayer(float x, float y, Tank tank)
    {
        if (!twoPlayerMode)
            return false;

        Tank? otherPlayer = ReferenceEquals(tank, player)
            ? secondPlayer
            : ReferenceEquals(tank, secondPlayer) ? player : null;
        if (otherPlayer is null)
            return false;

        return new Rectangle((int)x, (int)y, tank.Size, tank.Size)
            .Intersects(new Rectangle((int)otherPlayer.X, (int)otherPlayer.Y,
                otherPlayer.Size, otherPlayer.Size));
    }

    private bool SolidAtRectangle(float x, float y, int size)
    {
        int left = (int)(x + 1) / TileSize;
        int right = (int)(x + size - 1) / TileSize;
        int top = (int)(y + 1) / TileSize;
        int bottom = (int)(y + size - 1) / TileSize;

        for (int row = top; row <= bottom; row++)
        {
            for (int column = left; column <= right; column++)
            {
                Tile tile = TileAtPoint(new Point(column * TileSize, row * TileSize));
                if (tile is Tile.Brick or Tile.Steel or Tile.Water)
                    return true;
            }
        }

        return false;
    }

    private Tile TileAtPoint(Point point)
    {
        int column = point.X / TileSize;
        int row = point.Y / TileSize;
        if (column < 0 || row < 0 || column >= Columns || row >= Rows)
            return Tile.Steel;
        return map[row, column];
    }

    private void Shoot(Tank tank, bool fromPlayer)
    {
        if (tank.Cooldown > 0)
            return;

        Vector2 direction = GetMovement(tank.Direction);
        float centerX = tank.X + tank.Size / 2f;
        float centerY = tank.Y + tank.Size / 2f;
        bullets.Add(new Bullet
        {
            X = centerX - 3 + direction.X * 10,
            Y = centerY - 3 + direction.Y * 10,
            Dx = direction.X,
            Dy = direction.Y,
            Size = fromPlayer ? 14 : 14,
            Speed = fromPlayer ? 260 : 175,
            FromPlayer = fromPlayer
        });
        tank.Cooldown = fromPlayer ? 0.32f : GetEnemyFireCooldown();
    }

    private void UpdateBullets(float dt)
    {
        for (int i = bullets.Count - 1; i >= 0; i--)
        {
            Bullet bullet = bullets[i];
            bullet.X += bullet.Dx * bullet.Speed * dt;
            bullet.Y += bullet.Dy * bullet.Speed * dt;

            if (bullet.X < 0 || bullet.Y < 0 ||
                bullet.X > graphics.PreferredBackBufferWidth ||
                bullet.Y > graphics.PreferredBackBufferHeight)
            {
                bullets.RemoveAt(i);
                continue;
            }

            int column = (int)((bullet.X + bullet.Size / 2f) / TileSize);
            int row = (int)((bullet.Y + bullet.Size / 2f) / TileSize);
            Tile tile = column >= 0 && row >= 0 && column < Columns && row < Rows
                ? map[row, column]
                : Tile.Steel;

            if (tile == Tile.Steel)
            {
                bullets.RemoveAt(i);
                Burst(bullet.X, bullet.Y, Color.Silver, 3);
                continue;
            }

            if (tile == Tile.Brick)
            {
                bullets.RemoveAt(i);
                map[row, column] = Tile.Empty;
                Burst(column * TileSize + TileSize / 2, row * TileSize + TileSize / 2,
                    new Color(201, 106, 50), 5);
                continue;
            }

            Rectangle baseRect = new(
                baseTile.X * TileSize,
                baseTile.Y * TileSize,
                TileSize,
                TileSize);
            Rectangle bulletRect = new((int)bullet.X, (int)bullet.Y,
                bullet.Size, bullet.Size);

            if (baseRect.Intersects(bulletRect))
            {
                bullets.RemoveAt(i);
                baseDestroyed = true;
                state = GameState.GameOver;
                Burst(baseRect.Center.X, baseRect.Center.Y, Color.OrangeRed, 20);
                continue;
            }

            if (bullet.FromPlayer)
            {
                for (int enemyIndex = enemies.Count - 1; enemyIndex >= 0; enemyIndex--)
                {
                    Tank enemy = enemies[enemyIndex];
                    if (BulletHitsTank(bullet, enemy))
                    {
                        enemy.Hp--;
                        bullets.RemoveAt(i);
                        Burst(bullet.X, bullet.Y, Color.Gold, 7);
                        if (enemy.Hp <= 0)
                        {
                            Burst(enemy.X + 10, enemy.Y + 10, Color.Orange, 12);
                            enemies.RemoveAt(enemyIndex);
                            score += 100 + wave * 10;
                        }
                        break;
                    }
                }
            }
            else
            {
                Tank? hitPlayer = player.Invulnerable <= 0 &&
                    BulletHitsTank(bullet, player)
                    ? player
                    : secondPlayer is Tank second &&
                      second.Invulnerable <= 0 &&
                      BulletHitsTank(bullet, second) ? second : null;

                if (hitPlayer is not null)
                {
                    bullets.RemoveAt(i);
                    lives--;
                    Burst(hitPlayer.X + hitPlayer.Size / 2f,
                        hitPlayer.Y + hitPlayer.Size / 2f, Color.Red, 14);
                    if (lives <= 0)
                        state = GameState.GameOver;
                    else if (ReferenceEquals(hitPlayer, secondPlayer))
                        ResetSecondPlayer();
                    else
                        ResetPlayer();
                }
            }
        }
    }

    private static bool BulletHitsTank(Bullet bullet, Tank tank)
    {
        Rectangle bulletRect = new((int)bullet.X, (int)bullet.Y,
            bullet.Size, bullet.Size);
        Rectangle tankRect = new((int)tank.X, (int)tank.Y, tank.Size, tank.Size);
        return bulletRect.Intersects(tankRect);
    }

    private void UpdateParticles(float dt)
    {
        for (int i = particles.Count - 1; i >= 0; i--)
        {
            Particle particle = particles[i];
            particle.X += particle.Dx * dt;
            particle.Y += particle.Dy * dt;
            particle.Life -= dt;
            if (particle.Life <= 0)
                particles.RemoveAt(i);
        }
    }

    private void Burst(float x, float y, Color color, int count)
    {
        for (int i = 0; i < count; i++)
        {
            particles.Add(new Particle
            {
                X = x,
                Y = y,
                Dx = ((float)random.NextDouble() - 0.5f) * 100,
                Dy = ((float)random.NextDouble() - 0.5f) * 100,
                Life = 0.3f + (float)random.NextDouble() * 0.35f,
                Color = color
            });
        }
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.Black);
        spriteBatch.Begin(SpriteSortMode.Deferred,
            BlendState.AlphaBlend,
            SamplerState.PointClamp);

        DrawMap();

        if (player.Invulnerable <= 0 ||
            (int)(player.Invulnerable * 8) % 2 == 0)
        {
            DrawTank(player, true);
        }
        if (twoPlayerMode && secondPlayer is Tank second)
        {
            if (second.Invulnerable <= 0 ||
                (int)(second.Invulnerable * 8) % 2 == 0)
            {
                DrawTank(second, true, isSecondPlayer: true);
            }
        }
        foreach (Tank enemy in enemies)
            DrawTank(enemy, false);

        foreach (Bullet bullet in bullets)
        {
            Color color = bullet.FromPlayer ? Color.PaleGoldenrod : Color.Tomato;
            DrawRectangle((int)bullet.X, (int)bullet.Y,
                bullet.Size, bullet.Size, color);
        }

        foreach (Particle particle in particles)
            DrawRectangle((int)particle.X, (int)particle.Y, 3, 3, particle.Color);

        DrawHud();
        if (state == GameState.Ready)
        {
            DrawRectangle(new Rectangle(0, 0,
                Columns * TileSize, Rows * TileSize),
                new Color(0, 0, 0, 180));
            DrawText("BATTLECITY", 204, 175, 4, Color.Gold);

            DrawText(twoPlayerMode ? "PLAYERS 2" : "PLAYERS 1", 210, 250, 2,
                selectedMenuOption == MenuOption.Players ? Color.Gold : Color.White);

            DrawText($"MAP {GetSelectedMapName()}", 175, 295, 2,
                selectedMenuOption == MenuOption.Map ? Color.Gold : Color.White);

            DrawText($"DIFFICULTY {difficulty.ToString().ToUpperInvariant()}",
                175, 340, 2,
                selectedMenuOption == MenuOption.Difficulty ? Color.Gold : Color.White);

            DrawText(twoPlayerMode
                    ? "P1 WASD SPACE P2 ARROWS CTRL"
                    : "WASD OR ARROWS SPACE SHOOT",
                205, 385, 1, Color.White);
            DrawText("UP DOWN SELECT OPTION", 220, 415, 1, Color.White);
            DrawText("LEFT RIGHT CHANGE", 235, 435, 1, Color.White);
            DrawText("ENTER START", 232, 470, 2, Color.Gold);
        }
        else if (state == GameState.GameOver)
        {
            DrawRectangle(new Rectangle(0, 0,
                Columns * TileSize, Rows * TileSize),
                new Color(0, 0, 0, 190));
            string title = baseDestroyed ? "BASE DESTROYED" : "GAME OVER";
            DrawText(title, 216, 275, 3, baseDestroyed ? Color.OrangeRed : Color.Gold);
            DrawText($"SCORE {score}", 228, 325, 2, Color.White);
            DrawText("ENTER - NEW GAME", 192, 365, 2, Color.Gold);
        }

        spriteBatch.End();
        base.Draw(gameTime);
    }

    private string GetSelectedMapName()
    {
        string name = Path.GetFileNameWithoutExtension(mapFiles[selectedMapIndex])
            .Replace('_', ' ')
            .Replace('-', ' ');
        return name.Length <= 24 ? name : name.Substring(0, 24);
    }

    private void DrawMap()
    {
        for (int y = 0; y < Rows; y++)
        {
            for (int x = 0; x < Columns; x++)
            {
                Rectangle rectangle = new(
                    x * TileSize, y * TileSize, TileSize, TileSize);
                Tile tile = map[y, x];

                if (tile == Tile.Brick)
                {
                    DrawRectangle(rectangle, new Color(169, 74, 36));
                    DrawRectangle(new Rectangle(rectangle.X + 2, rectangle.Y + 2,
                        rectangle.Width - 4, 10), new Color(217, 138, 81));
                }
                else if (tile == Tile.Steel)
                {
                    DrawRectangle(rectangle, new Color(105, 115, 122));
                    DrawRectangle(new Rectangle(rectangle.X + 3, rectangle.Y + 3,
                        rectangle.Width - 6, rectangle.Height - 6),
                        new Color(170, 179, 183));
                }
                else if (tile == Tile.Water)
                {
                    DrawRectangle(rectangle, new Color(22, 109, 161));
                    for (int i = 0; i < 3; i++)
                    {
                        DrawRectangle(rectangle.X + i * 8,
                            rectangle.Y + 5 + i % 2 * 7, 5, 3,
                            new Color(101, 182, 216));
                    }
                }
                else if (tile == Tile.Bush)
                {
                    DrawRectangle(new Rectangle(rectangle.X + 2, rectangle.Y + 2,
                        rectangle.Width - 4, rectangle.Height - 4),
                        new Color(45, 145, 55, 199));
                }
            }
        }

        Rectangle baseRectangle = new(
            baseTile.X * TileSize,
            baseTile.Y * TileSize,
            TileSize,
            TileSize);
        DrawRectangle(new Rectangle(baseRectangle.X + 5, baseRectangle.Y + 5,
            14, 14), baseDestroyed ? new Color(57, 32, 32) : Color.LightGray);
        DrawRectangle(new Rectangle(baseRectangle.Center.X - 8,
            baseRectangle.Center.Y - 8, 16, 16),
            baseDestroyed ? new Color(138, 32, 32) : Color.Gold);
    }

    private void DrawTank(Tank tank, bool isPlayer, bool isSecondPlayer = false)
    {
        Color bodyColor = isPlayer
            ? isSecondPlayer ? new Color(40, 190, 255) : new Color(229, 208, 0)
            : tank.Strong ? new Color(221, 42, 42) : new Color(168, 168, 168);
        Color centerColor = isPlayer
            ? isSecondPlayer ? new Color(150, 230, 255) : new Color(255, 243, 106)
            : Color.LightGray;

        DrawRectangle((int)tank.X, (int)tank.Y,
            tank.Size, tank.Size, bodyColor);
        DrawRectangle((int)tank.X - 1, (int)tank.Y, 5, tank.Size, Color.DarkGray);
        DrawRectangle((int)tank.X + tank.Size - 4, (int)tank.Y,
            5, tank.Size, Color.DarkGray);
        DrawRectangle((int)tank.X + 5, (int)tank.Y + 5,
            10, 10, centerColor);

        int barrelX = (int)tank.X + 8;
        int barrelY = (int)tank.Y - 2;
        int barrelWidth = 4;
        int barrelHeight = 12;

        if (tank.Direction == Direction.Down)
        {
            barrelX = (int)tank.X + 8;
            barrelY = (int)tank.Y + 10;
        }
        else if (tank.Direction == Direction.Left)
        {
            barrelX = (int)tank.X - 2;
            barrelY = (int)tank.Y + 8;
            barrelWidth = 12;
            barrelHeight = 4;
        }
        else if (tank.Direction == Direction.Right)
        {
            barrelX = (int)tank.X + 10;
            barrelY = (int)tank.Y + 8;
            barrelWidth = 12;
            barrelHeight = 4;
        }

        DrawRectangle(barrelX, barrelY, barrelWidth, barrelHeight, Color.DarkGray);
    }

    private void DrawRectangle(Rectangle rectangle, Color color)
    {
        spriteBatch.Draw(pixel, rectangle, color);
    }

    private void DrawRectangle(int x, int y, int width, int height, Color color)
    {
        DrawRectangle(new Rectangle(x, y, width, height), color);
    }

    private void DrawHud()
    {
        DrawText($"SCORE {score}", 8, 6, 1, Color.White);
        DrawText($"LIVES {lives}", 448, 6, 1, Color.White);
        DrawText($"WAVE {wave}", 552, 6, 1, Color.White);
    }

    private void DrawText(string text, int x, int y, int scale, Color color)
    {
        int cursor = x;
        foreach (char character in text.ToUpperInvariant())
        {
            if (character == ' ')
            {
                cursor += 4 * scale;
                continue;
            }

            if (!FontPatterns.TryGetValue(character, out string[]? pattern))
                pattern = FontPatterns['?'];

            for (int row = 0; row < pattern.Length; row++)
            {
                for (int column = 0; column < pattern[row].Length; column++)
                {
                    if (pattern[row][column] == '#')
                    {
                        DrawRectangle(cursor + column * scale,
                            y + row * scale,
                            scale,
                            scale,
                            color);
                    }
                }
            }
            cursor += 6 * scale;
        }
    }

    private static readonly Dictionary<char, string[]> FontPatterns =
        new()
        {
            ['A'] = new[] { " ### ", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" },
            ['B'] = new[] { "#### ", "#   #", "#   #", "#### ", "#   #", "#   #", "#### " },
            ['C'] = new[] { " ####", "#    ", "#    ", "#    ", "#    ", "#    ", " ####" },
            ['D'] = new[] { "#### ", "#   #", "#   #", "#   #", "#   #", "#   #", "#### " },
            ['E'] = new[] { "#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#####" },
            ['G'] = new[] { " ####", "#    ", "#    ", "# ###", "#   #", "#   #", " ####" },
            ['I'] = new[] { "#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "#####" },
            ['L'] = new[] { "#    ", "#    ", "#    ", "#    ", "#    ", "#    ", "#####" },
            ['M'] = new[] { "#   #", "## ##", "# # #", "#   #", "#   #", "#   #", "#   #" },
            ['N'] = new[] { "#   #", "##  #", "# # #", "#  ##", "#   #", "#   #", "#   #" },
            ['O'] = new[] { " ### ", "#   #", "#   #", "#   #", "#   #", "#   #", " ### " },
            ['R'] = new[] { "#### ", "#   #", "#   #", "#### ", "# #  ", "#  # ", "#   #" },
            ['S'] = new[] { " ####", "#    ", "#    ", " ### ", "    #", "    #", "#### " },
            ['T'] = new[] { "#####", "  #  ", "  #  ", "  #  ", "  #  ", "  #  ", "  #  " },
            ['U'] = new[] { "#   #", "#   #", "#   #", "#   #", "#   #", "#   #", " ### " },
            ['V'] = new[] { "#   #", "#   #", "#   #", "#   #", "#   #", " # # ", "  #  " },
            ['W'] = new[] { "#   #", "#   #", "#   #", "#   #", "# # #", "## ##", "#   #" },
            ['X'] = new[] { "#   #", "#   #", " # # ", "  #  ", " # # ", "#   #", "#   #" },
            ['Y'] = new[] { "#   #", "#   #", " # # ", "  #  ", "  #  ", "  #  ", "  #  " },
            ['H'] = new[] { "#   #", "#   #", "#   #", "#####", "#   #", "#   #", "#   #" },
            ['P'] = new[] { "#### ", "#   #", "#   #", "#### ", "#    ", "#    ", "#    " },
            ['K'] = new[] { "#   #", "#  # ", "# #  ", "##   ", "# #  ", "#  # ", "#   #" },
            ['F'] = new[] { "#####", "#    ", "#    ", "#### ", "#    ", "#    ", "#    " },
            ['J'] = new[] { "  ###", "   # ", "   # ", "   # ", "#  # ", "#  # ", " ##  " },
            ['Q'] = new[] { " ### ", "#   #", "#   #", "# # #", "#  ##", " ### ", "    #" },
            ['Z'] = new[] { "#####", "   # ", "  #  ", " #   ", "#    ", "#    ", "#####" },
            ['0'] = new[] { " ### ", "#   #", "#  ##", "# # #", "##  #", "#   #", " ### " },
            ['1'] = new[] { "  #  ", " ##  ", "# #  ", "  #  ", "  #  ", "  #  ", "#####"},
            ['2'] = new[] { " ### ", "#   #", "    #", "#### ", " #   ", "#    ", "#####" },
            ['3'] = new[] { "#### ", "    #", "    #", "#### ", "    #", "    #", "#### " },
            ['4'] = new[] { "#   #", "#   #", "#   #", "#####", "    #", "    #", "    #" },
            ['5'] = new[] { "#####", "#    ", "#    ", "#### ", "    #", "#   #", " ### " },
            ['6'] = new[] { " ### ", "#    ", "#    ", "#### ", "#   #", "#   #", " ### " },
            ['7'] = new[] { "#####", "    #", "   # ", " ####", " #   ", "#    ", "#    " },
            ['8'] = new[] { " ### ", "#   #", "#   #", " ### ", "#   #", "#   #", " ### " },
            ['9'] = new[] { " ### ", "#   #", "#   #", " ####", "    #", "    #", " ### " },
            ['-'] = new[] { "     ", "     ", "     ", "#####", "     ", "     ", "     " },
            ['?'] = new[] { " ### ", "#   #", "    #", "  ## ", "  #  ", "     ", "  #  " }
        };
}