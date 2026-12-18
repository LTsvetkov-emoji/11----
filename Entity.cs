using Microsoft.Xna.Framework;

public class Entity
{
    public Vector2 Position;
    public Rectangle ViewRect;
    public Rectangle Collider;

    private Vector2 _velocity;
    private Point _colliderHalfSize;

    private const float _jumpForce = -300;

    public Entity(
        Vector2 InitialPosition,
        Point viewSize,
        Point colliderSize)
    {
        Position = InitialPosition;

        ViewRect.Location = Position.ToPoint();
        ViewRect.Size     = viewSize;

        Collider.Location = ViewRect.Center;
        Collider.Size     = colliderSize;
        _colliderHalfSize = colliderSize / 2;
        
        
    }

    public void ApplyVelocity(float x, float y)
    {
        _velocity.X += x;
        _velocity.Y += y;

        UpdateColliders();
    }

    public void Jump(float deltaTime)
    {
        _velocity.Y = _jumpForce * (float)deltaTime;
        UpdateColliders();
    }

    public void UpdateColliders()
    {
        Position += _velocity;
        ViewRect.Location = Position.ToPoint();
        Collider.Location = ViewRect.Center - _colliderHalfSize;
    }
    public void Reset(Vector2 newPosition)
{
    Position = newPosition;
    _velocity = Vector2.Zero;

    ViewRect.Location = Position.ToPoint();
    Collider.Location = ViewRect.Center - _colliderHalfSize;
}
}