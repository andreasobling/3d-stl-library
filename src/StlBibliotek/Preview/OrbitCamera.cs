using System.Windows.Media.Media3D;

namespace StlBibliotek;

internal sealed class OrbitCamera
{
    private const double InitialYaw = 1.05;
    private const double InitialPitch = 0.42;
    private double yaw = InitialYaw;
    private double pitch = InitialPitch;
    private double zoom = 1;
    private Vector3D halfSize = new(0.5, 0.5, 0.5);

    public void Reset()
    {
        yaw = InitialYaw;
        pitch = InitialPitch;
        zoom = 1;
        halfSize = new(0.5, 0.5, 0.5);
    }

    public void SetModelSize(Vector3D size)
    {
        double span = Math.Max(size.X, Math.Max(size.Y, size.Z));
        halfSize = size / (2 * span);
    }

    public void Rotate(double dx, double dy)
    {
        yaw += dx * 0.011;
        pitch = Math.Clamp(pitch + dy * 0.011, -1.55, 1.55);
    }

    public void Zoom(int wheelDelta) =>
        zoom = Math.Clamp(zoom * Math.Pow(1.15, -wheelDelta / 120.0), 0.2, 5);

    public (Point3D Position, Vector3D LookDirection) GetView(double width, double height, double fieldOfView)
    {
        double aspect = Math.Max(0.1, width / Math.Max(1, height));
        double horizontal = Math.Tan(fieldOfView * Math.PI / 360);
        double vertical = horizontal / aspect;
        // Fit the initial view once per viewport size and keep that scale during orbit.
        var home = Direction(InitialYaw, InitialPitch);
        var right = Vector3D.CrossProduct(new Vector3D(0, 0, 1), home);
        right.Normalize();
        var up = Vector3D.CrossProduct(home, right);
        double fit = halfSize.Length;
        for (int corner = 0; corner < 8; corner++)
        {
            var point = new Vector3D((corner & 1) == 0 ? halfSize.X : -halfSize.X,
                (corner & 2) == 0 ? halfSize.Y : -halfSize.Y,
                (corner & 4) == 0 ? halfSize.Z : -halfSize.Z);
            double side = Math.Abs(Vector3D.DotProduct(point, right)) / horizontal;
            double heightRatio = Math.Abs(Vector3D.DotProduct(point, up)) / vertical;
            fit = Math.Max(fit, Vector3D.DotProduct(point, home) + 1.12 * Math.Max(side, heightRatio));
        }

        var direction = Direction(yaw, pitch);
        return ((Point3D)(fit * zoom * direction), -direction);
    }

    private static Vector3D Direction(double yaw, double pitch) =>
        new(Math.Cos(pitch) * Math.Sin(yaw), Math.Cos(pitch) * Math.Cos(yaw), Math.Sin(pitch));
}