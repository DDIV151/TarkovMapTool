namespace TarkovMapTool.Core;

/// <summary>
/// 二维仿射变换。本文约定 <see cref="AffineTransform"/> 正向表示 像素坐标 → 游戏坐标：
/// gx = A*px + B*py + C, gz = D*px + E*py + F。
/// 通过 <see cref="TryGetInverse"/> 可得到 游戏坐标 → 像素坐标 的逆变换。
/// </summary>
public readonly struct AffineTransform
{
    public double A { get; }
    public double B { get; }
    public double C { get; }
    public double D { get; }
    public double E { get; }
    public double F { get; }

    public AffineTransform(double a, double b, double c, double d, double e, double f)
    {
        A = a;
        B = b;
        C = c;
        D = d;
        E = e;
        F = f;
    }

    public static AffineTransform FromMapConfig(MapConfig map) => new(
        map.AffineA, map.AffineB, map.AffineC,
        map.AffineD, map.AffineE, map.AffineF);

    /// <summary>线性部分是否全为 0（即从未校准）。</summary>
    public bool IsUnset =>
        Math.Abs(A) <= 1e-9 && Math.Abs(B) <= 1e-9 &&
        Math.Abs(D) <= 1e-9 && Math.Abs(E) <= 1e-9;

    public bool HasValue => !IsUnset;

    public double Determinant => A * E - B * D;

    public (double X, double Z) ToGame(double px, double py) =>
        (A * px + B * py + C, D * px + E * py + F);

    public bool TryGetInverse(out AffineTransform inverse)
    {
        double det = Determinant;
        if (Math.Abs(det) < 1e-12)
        {
            inverse = default;
            return false;
        }

        // 逆矩阵：px = (E*gx - B*gz + (B*F - E*C)) / det
        //         py = (-D*gx + A*gz + (D*C - A*F)) / det
        inverse = new AffineTransform(
            E / det, -B / det, (B * F - E * C) / det,
            -D / det, A / det, (D * C - A * F) / det);
        return true;
    }
}
