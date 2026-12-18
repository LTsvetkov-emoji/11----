
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace first_game2;

public class Game1 : Game
{
    private GraphicsDeviceManager _graphics;
    private SpriteBatch _spriteBatch;

    private Texture2D _pixelTexture;
    private Texture2D _bgTexture;
    private Texture2D _obstacleTexture;

    private Entity _player;
    private Texture2D _playerTexture;

    private Entity _obstacleTop;
    private Vector2 _obstaclePosition;
    private Vector2 _obstacleSize;
    private float _obstacleSpeed = 125f;
    private Rectangle _obstacleRectTop;
    private Rectangle _obstacleRectBottom;
    private Rectangle _obstacleGap;

    private SpriteFont _drumnikFont;

    private Vector2 _scoreTextPosition = new Vector2(128, 128);
    private Vector2 _scoreTextOrigin;

    private Vector2 _screenSize;

    private float _gravity = 9.8f;
    private double _lastTime = 0;

    private float randomPosition;
    private int _score = 0;

    private enum GameState
    {
        Menu,
        Playing,
        GameOver
    }

    private GameState _gameState = GameState.Menu;

    private MouseState _previousMouseState;

    public Game1()
    {
        _graphics = new GraphicsDeviceManager(this);
        Content.RootDirectory = "Content";
        IsMouseVisible = true;

        _screenSize = new Vector2(1280, 720);
    }

    protected override void Initialize()
    {
        _graphics.PreferredBackBufferWidth = (int)_screenSize.X;
        _graphics.PreferredBackBufferHeight = (int)_screenSize.Y;
        _graphics.ApplyChanges();

        _pixelTexture = new Texture2D(GraphicsDevice, 1, 1);

        _player = new Entity(
            new Vector2(128, 256),
            new Point(80, 80),
            new Point(64, 64)
        );

        _obstacleTop = new Entity(
            new Vector2(_screenSize.X + 76, 0),
            new Point(76, 128),
            new Point(42, 128)
        );

        _obstacleSize = new Vector2(76, 128);

        _obstaclePosition = new Vector2(
            _screenSize.X - _obstacleSize.X,
            _screenSize.Y / 2 - _obstacleSize.Y
        );

        _obstacleRectTop = new Rectangle();
        _obstacleRectBottom = new Rectangle();

        _obstacleGap = new Rectangle(
            (int)(_screenSize.X / 2) - 128,
            (int)(_screenSize.Y / 2) - 128,
            64,
            256
        );

        base.Initialize();
    }

    protected override void LoadContent()
    {
        _spriteBatch = new SpriteBatch(GraphicsDevice);

        _playerTexture = Content.Load<Texture2D>(
            "SpriteSheets/spritesheet-enemies-double");

        _bgTexture = Content.Load<Texture2D>(
            "SpriteSheets/background-mountain");

        _obstacleTexture = Content.Load<Texture2D>(
            "SpriteSheets/log-1");

        _drumnikFont = Content.Load<SpriteFont>(
            "Fonts/DrumnikFontDescription");

        _scoreTextOrigin = _drumnikFont.MeasureString("Score: 0");

        _pixelTexture.SetData(new[] { Color.BurlyWood });
    }

    private void StartGame()
    {
        _score = 0;

       _player.Reset(new Vector2(128, 256));

        _obstacleTop.Position = new Vector2(_screenSize.X + 76, 0);

        _obstaclePosition = new Vector2(
            _screenSize.X - _obstacleSize.X,
            200
        );

        _obstacleGap.Location = _obstaclePosition.ToPoint();

        _obstacleTop.ViewRect.Height = 200;
        _obstacleTop.Collider.Height = 200;

        _obstacleTop.UpdateColliders();

        _gameState = GameState.Playing;
        _lastTime = 0;
    }

    protected override void Update(GameTime gameTime)
    {
        if (GamePad.GetState(PlayerIndex.One).Buttons.Back == ButtonState.Pressed
            || Keyboard.GetState().IsKeyDown(Keys.Escape))
        {
            Exit();
        }

        MouseState mouseState = Mouse.GetState();

        Rectangle playButton = new Rectangle(500, 300, 280, 80);
        Rectangle exitButton = new Rectangle(500, 420, 280, 80);

        bool mouseClicked =
            mouseState.LeftButton == ButtonState.Pressed &&
            _previousMouseState.LeftButton == ButtonState.Released;

        if (_gameState == GameState.Menu)
        {
            if (mouseClicked)
            {
                if (playButton.Contains(mouseState.Position))
                {
                    StartGame();
                }

                if (exitButton.Contains(mouseState.Position))
                {
                    Exit();
                }
            }
        }
        else if (_gameState == GameState.Playing)
        {
            float deltaTime = (float)gameTime.ElapsedGameTime.TotalSeconds;

            _player.ApplyVelocity(0, _gravity * deltaTime);

            if (Keyboard.GetState().IsKeyDown(Keys.Space))
            {
                _player.Jump(deltaTime);
            }

            _obstacleTop.Position.X -= _obstacleSpeed * deltaTime;

            _obstacleTop.UpdateColliders();

            if (_obstacleTop.Position.X <= (-_obstacleSize.X - 27))
            {
                _obstacleTop.Position.X = _screenSize.X + 76;

                _score++;

                Random rnd = new Random();

                int randomPosition = rnd.Next(128, 448);

                Point newGapPoint = new Point(
                    _obstaclePosition.ToPoint().X,
                    randomPosition
                );

                _obstacleTop.ViewRect.Height = randomPosition;
                _obstacleTop.Collider.Height = randomPosition;

                _obstaclePosition = newGapPoint.ToVector2();

                _obstacleGap.Location = newGapPoint;
            }

            _obstacleGap.Location = _obstaclePosition.ToPoint();

            _obstacleRectTop.Location = new Point(
                (int)_obstaclePosition.X,
                0
            );

            _obstacleRectTop.Width = 64;
            _obstacleRectTop.Height = _obstacleGap.Location.Y;

            _obstacleRectBottom.Location = new Point(
                (int)_obstaclePosition.X,
                _obstacleGap.Location.Y + _obstacleGap.Height
            );

            _obstacleRectBottom.Width = 64;

            _obstacleRectBottom.Height =
                (int)_screenSize.Y -
                _obstacleGap.Location.Y -
                _obstacleGap.Height;

            bool isPlayerColliding =
                _obstacleTop.Collider.Intersects(_player.Collider) ||
                _obstacleRectBottom.Intersects(_player.Collider) ||
                _obstacleRectTop.Intersects(_player.Collider);

            if (isPlayerColliding)
            {
                _gameState = GameState.GameOver;
            }

            bool isOutOfScreen =
                _player.Collider.Bottom >= _screenSize.Y ||
                _player.Collider.Right >= _screenSize.X ||
                _player.Collider.Top <= 0 ||
                _player.Collider.Left <= 0;

            if (isOutOfScreen)
            {
                _gameState = GameState.GameOver;
            }
        }
        else if (_gameState == GameState.GameOver)
        {
            if (Keyboard.GetState().IsKeyDown(Keys.Enter))
            {
                StartGame();
            }
        }

        _previousMouseState = mouseState;

        base.Update(gameTime);
    }

    protected override void Draw(GameTime gameTime)
    {
        GraphicsDevice.Clear(Color.CornflowerBlue);

        _spriteBatch.Begin();

        Rectangle bgRectangle = new Rectangle(
            0,
            0,
            (int)_screenSize.X,
            (int)_screenSize.Y
        );

        _spriteBatch.Draw(
            _bgTexture,
            bgRectangle,
            Color.White
        );

        if (_gameState == GameState.Menu)
        {
            _spriteBatch.DrawString(
                _drumnikFont,
                "MY FLAPPY GAME",
                new Vector2(390, 150),
                Color.White,
                0,
                Vector2.Zero,
                2,
                SpriteEffects.None,
                0
            );

            _spriteBatch.Draw(
                _pixelTexture,
                new Rectangle(500, 300, 280, 80),
                Color.DarkGreen
            );

            _spriteBatch.DrawString(
                _drumnikFont,
                "PLAY",
                new Vector2(590, 320),
                Color.White
            );

            _spriteBatch.Draw(
                _pixelTexture,
                new Rectangle(500, 420, 280, 80),
                Color.DarkRed
            );

            _spriteBatch.DrawString(
                _drumnikFont,
                "EXIT",
                new Vector2(590, 440),
                Color.White
            );
        }
        else if (_gameState == GameState.Playing)
        {
            _spriteBatch.Draw(
                _pixelTexture,
                _player.Collider,
                Color.White
            );

            _spriteBatch.Draw(
                _playerTexture,
                _player.ViewRect,
                new Rectangle(256, 256, 128, 128),
                Color.White
            );

            _spriteBatch.Draw(
                _pixelTexture,
                _obstacleTop.Collider,
                Color.White
            );

            _spriteBatch.Draw(
                _obstacleTexture,
                _obstacleTop.ViewRect,
                Color.White
            );

            _spriteBatch.Draw(
                _obstacleTexture,
                _obstacleRectBottom,
                Color.IndianRed
            );

            _spriteBatch.DrawString(
                _drumnikFont,
                $"Score: {_score}",
                _scoreTextPosition,
                Color.White
            );
        }
        else if (_gameState == GameState.GameOver)
        {
            _spriteBatch.DrawString(
                _drumnikFont,
                "GAME OVER",
                new Vector2(450, 250),
                Color.Red,
                0,
                Vector2.Zero,
                2,
                SpriteEffects.None,
                0
            );

            _spriteBatch.DrawString(
                _drumnikFont,
                $"Score: {_score}",
                new Vector2(500, 350),
                Color.White
            );

            _spriteBatch.DrawString(
                _drumnikFont,
                "Press ENTER to restart",
                new Vector2(400, 450),
                Color.White
            );
        }

        _spriteBatch.End();

        base.Draw(gameTime);
    }
}
