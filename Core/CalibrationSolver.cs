namespace TarkovMapTool.Core;

/// <summary>一次校准拟合的结果。</summary>
public sealed class CalibrationResult
{
    public required AffineTransform Affine { get; init; }

    /// <summary>2 个点时使用相似变换（旋转 + 统一缩放）；3 个点及以上使用一般仿射最小二乘。</summary>
    public required bool IsSimilarity { get; init; }

    public required double RmsError { get; init; }
    public required double MaxError { get; init; }
    public required IReadOnlyList<double> Residuals { get; init; }
}

/// <summary>
/// 根据 像素坐标 → 游戏坐标 的校准点拟合仿射变换。
/// 2 个点：相似变换（保持比例和角度）；3 个及以上：Householder QR 求解最小二乘。
/// </summary>
public static class CalibrationSolver
{
    private const int Unknowns = 3;

    public static bool TrySolve(
        IReadOnlyList<CalibrationPointRecord>? points,
        out CalibrationResult? result,
        out string? error)
    {
        result = null;
        error = null;

        if (points == null || points.Count < 2)
        {
            error = "至少需要 2 个校准点。";
            return false;
        }

        foreach (CalibrationPointRecord p in points)
        {
            if (!IsFinite(p.ImageX) || !IsFinite(p.ImageY) || !IsFinite(p.GameX) || !IsFinite(p.GameZ))
            {
                error = "校准点包含无效数字。";
                return false;
            }
        }

        AffineTransform affine;
        bool isSimilarity = points.Count == 2;

        if (isSimilarity)
        {
            if (!TrySolveSimilarity(points[0], points[1], out affine, out error))
                return false;
        }
        else
        {
            if (!TrySolveAffine(points, out affine, out error))
                return false;
        }

        if (Math.Abs(affine.Determinant) < 1e-12)
        {
            error = "计算结果退化（行列式为 0），请检查校准点是否合理。";
            return false;
        }

        double[] residuals = new double[points.Count];
        double maxError = 0;
        double sumSquares = 0;
        for (int i = 0; i < points.Count; i++)
        {
            CalibrationPointRecord p = points[i];
            var (gx, gz) = affine.ToGame(p.ImageX, p.ImageY);
            double err = Math.Sqrt((gx - p.GameX) * (gx - p.GameX) + (gz - p.GameZ) * (gz - p.GameZ));
            residuals[i] = err;
            sumSquares += err * err;
            if (err > maxError) maxError = err;
        }

        result = new CalibrationResult
        {
            Affine = affine,
            IsSimilarity = isSimilarity,
            RmsError = Math.Sqrt(sumSquares / points.Count),
            MaxError = maxError,
            Residuals = residuals,
        };
        return true;
    }

    private static bool TrySolveSimilarity(
        CalibrationPointRecord p1,
        CalibrationPointRecord p2,
        out AffineTransform affine,
        out string? error)
    {
        affine = default;
        error = null;

        double dx = p2.ImageX - p1.ImageX;
        double dy = p2.ImageY - p1.ImageY;
        double dgx = p2.GameX - p1.GameX;
        double dgz = p2.GameZ - p1.GameZ;
        double denom = dx * dx + dy * dy;
        if (denom < 1e-12)
        {
            error = "两个校准点的像素位置重合，无法校准。";
            return false;
        }

        // 复数乘法形式： (a + i*b) * (dx + i*dy) = dgx + i*dgz
        double a = (dgx * dx + dgz * dy) / denom;
        double b = (dgz * dx - dgx * dy) / denom;
        double c = p1.GameX - a * p1.ImageX + b * p1.ImageY;
        double f = p1.GameZ - b * p1.ImageX - a * p1.ImageY;

        // gx = a*px - b*py + c, gz = b*px + a*py + f
        affine = new AffineTransform(a, -b, c, b, a, f);
        return true;
    }

    private static bool TrySolveAffine(
        IReadOnlyList<CalibrationPointRecord> points,
        out AffineTransform affine,
        out string? error)
    {
        affine = default;
        error = null;

        int n = points.Count;
        double[,] design = new double[n, Unknowns];
        double[] targetX = new double[n];
        double[] targetZ = new double[n];
        for (int i = 0; i < n; i++)
        {
            design[i, 0] = points[i].ImageX;
            design[i, 1] = points[i].ImageY;
            design[i, 2] = 1.0;
            targetX[i] = points[i].GameX;
            targetZ[i] = points[i].GameZ;
        }

        if (!TrySolveLeastSquares(design, targetX, targetZ, out double[] x, out double[] z, out error))
            return false;

        affine = new AffineTransform(x[0], x[1], x[2], z[0], z[1], z[2]);
        return true;
    }

    /// <summary>
    /// 对同一设计矩阵的两个右端项做 Householder QR 最小二乘求解（n 行 3 列，n ≥ 3）。
    /// 相比正规方程，QR 不会把条件数平方，数值更稳定。
    /// </summary>
    private static bool TrySolveLeastSquares(
        double[,] design,
        double[] targetX,
        double[] targetZ,
        out double[] solutionX,
        out double[] solutionZ,
        out string? error)
    {
        solutionX = new double[Unknowns];
        solutionZ = new double[Unknowns];
        error = null;

        int n = design.GetLength(0);
        if (n < Unknowns)
        {
            error = "校准点数量不足。";
            return false;
        }

        double[,] r = new double[n, Unknowns];
        double[] qx = new double[n];
        double[] qz = new double[n];
        double[] colScale = new double[Unknowns];
        for (int j = 0; j < Unknowns; j++)
        {
            double sum = 0;
            for (int i = 0; i < n; i++)
            {
                double value = design[i, j];
                r[i, j] = value;
                sum += value * value;
            }
            colScale[j] = Math.Sqrt(sum);
        }
        Array.Copy(targetX, qx, n);
        Array.Copy(targetZ, qz, n);

        double[] v = new double[n];
        for (int k = 0; k < Unknowns; k++)
        {
            double norm = 0;
            for (int i = k; i < n; i++) norm += r[i, k] * r[i, k];
            norm = Math.Sqrt(norm);

            double tolerance = 1e-9 * Math.Max(1.0, colScale[k]);
            if (norm < tolerance)
            {
                error = "校准点共线或重合，无法确定仿射变换。请让校准点分布更分散。";
                return false;
            }

            double alpha = r[k, k] >= 0 ? -norm : norm;
            double v0 = r[k, k] - alpha;
            v[k] = v0;
            for (int i = k + 1; i < n; i++) v[i] = r[i, k];

            double vNormSq = v0 * v0;
            for (int i = k + 1; i < n; i++) vNormSq += v[i] * v[i];
            if (vNormSq < 1e-300)
            {
                error = "校准点共线或重合，无法确定仿射变换。请让校准点分布更分散。";
                return false;
            }
            double beta = 2.0 / vNormSq;

            // 应用反射到剩余列
            for (int j = k + 1; j < Unknowns; j++)
            {
                double dot = 0;
                for (int i = k; i < n; i++) dot += v[i] * r[i, j];
                double factor = beta * dot;
                for (int i = k; i < n; i++) r[i, j] -= factor * v[i];
            }
            // 应用反射到两个右端项
            double dotX = 0, dotZ = 0;
            for (int i = k; i < n; i++)
            {
                dotX += v[i] * qx[i];
                dotZ += v[i] * qz[i];
            }
            double factorX = beta * dotX, factorZ = beta * dotZ;
            for (int i = k; i < n; i++)
            {
                qx[i] -= factorX * v[i];
                qz[i] -= factorZ * v[i];
            }

            r[k, k] = alpha;
            for (int i = k + 1; i < n; i++) r[i, k] = 0;
        }

        // 回代 R * x = Q^T * b
        if (!BackSubstitute(r, qx, solutionX, out error)) return false;
        if (!BackSubstitute(r, qz, solutionZ, out error)) return false;
        return true;
    }

    private static bool BackSubstitute(double[,] r, double[] rhs, double[] solution, out string? error)
    {
        error = null;
        for (int i = Unknowns - 1; i >= 0; i--)
        {
            double sum = rhs[i];
            for (int j = i + 1; j < Unknowns; j++) sum -= r[i, j] * solution[j];
            double diag = r[i, i];
            if (Math.Abs(diag) < 1e-12)
            {
                error = "校准矩阵奇异，无法计算仿射变换。请确保校准点不共线且分布均匀。";
                return false;
            }
            solution[i] = sum / diag;
        }
        return true;
    }

    private static bool IsFinite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
}
