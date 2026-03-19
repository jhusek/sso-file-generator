namespace SsoTemplateFileGenerator
{
    /// <summary>
    /// Evaluates Zernike polynomials using the Noll convention on the unit disk.
    /// Positions are normalized by the wafer radius (150 mm): ρ = r / 150, φ = atan2(y, x).
    /// Polynomials outside the unit disk (ρ > 1) are evaluated but are not orthogonal there;
    /// field centers within the wafer edge will have ρ ≤ 1 by construction.
    /// </summary>
    public static class ZernikePolynomials
    {
        private const double WaferRadiusMm = 150.0;

        // Pre-computed Noll index → (n, m) mapping (indices 1-based, up to j=21 covers order 5)
        // Noll ordering: j=1→(0,0), 2→(1,1), 3→(1,-1), 4→(2,0), 5→(2,-2), 6→(2,2), ...
        private static readonly (int n, int m)[] NollTable = BuildNollTable(28);

        /// <summary>
        /// Returns the combined (X, Y) basis vector of length 2*numTerms,
        /// where numTerms Zernike polynomials (Noll indices 1..numTerms) are evaluated.
        /// Layout: [Z1..Zp for X | Z1..Zp for Y].
        /// </summary>
        public static double[] Evaluate(double xMm, double yMm, int numTerms)
        {
            double rho = Math.Sqrt(xMm * xMm + yMm * yMm) / WaferRadiusMm;
            double phi = Math.Atan2(yMm, xMm);

            double[] z = new double[numTerms];
            for (int j = 1; j <= numTerms; j++)
                z[j - 1] = EvaluateNoll(j, rho, phi);

            double[] basis = new double[2 * numTerms];
            for (int i = 0; i < numTerms; i++)
            {
                basis[i]            = z[i]; // X direction
                basis[i + numTerms] = z[i]; // Y direction
            }
            return basis;
        }

        /// <summary>Evaluates Zernike polynomial with Noll index j at (ρ, φ).</summary>
        public static double EvaluateNoll(int j, double rho, double phi)
        {
            var (n, m) = NollTable[j - 1];
            double norm = m == 0 ? Math.Sqrt(n + 1) : Math.Sqrt(2 * (n + 1));
            double radial = RadialPolynomial(n, Math.Abs(m), rho);

            return m > 0 ? norm * radial * Math.Cos(m * phi)
                 : m < 0 ? norm * radial * Math.Sin(-m * phi)
                         : norm * radial;
        }

        /// <summary>
        /// Computes the radial polynomial R_n^m(ρ) using the standard formula.
        /// </summary>
        public static double RadialPolynomial(int n, int absM, double rho)
        {
            double result = 0;
            int steps = (n - absM) / 2;
            for (int s = 0; s <= steps; s++)
            {
                double sign = (s % 2 == 0) ? 1.0 : -1.0;
                double coeff = sign * Factorial(n - s)
                    / (Factorial(s) * Factorial((n + absM) / 2 - s) * Factorial((n - absM) / 2 - s));
                result += coeff * Math.Pow(rho, n - 2 * s);
            }
            return result;
        }

        /// <summary>
        /// Returns how many Zernike terms correspond to 'order' (radial order ≤ order).
        /// Count = (order+1)*(order+2)/2.
        /// </summary>
        public static int BasisCount(int order) => (order + 1) * (order + 2) / 2;

        // ─────────────────────────────────────────────────────────────────────
        // Noll index table construction
        // ─────────────────────────────────────────────────────────────────────

        private static (int n, int m)[] BuildNollTable(int maxJ)
        {
            var table = new (int n, int m)[maxJ];
            int j = 0;
            for (int n = 0; j < maxJ; n++)
            {
                // For radial order n, generate all allowed m values in Noll order
                // m values: 0, ±2, ±4... (even n) or ±1, ±3... (odd n), range -n..n
                var mVals = new List<int>();
                for (int m = -n; m <= n; m++)
                    if ((n - Math.Abs(m)) % 2 == 0)
                        mVals.Add(m);

                // Noll ordering within a row: ascending |m|, positive before negative
                mVals.Sort((a, b) =>
                {
                    int cmp = Math.Abs(a).CompareTo(Math.Abs(b));
                    if (cmp != 0) return cmp;
                    return b.CompareTo(a); // positive m first
                });

                foreach (int m in mVals)
                {
                    if (j >= maxJ) break;
                    table[j++] = (n, m);
                }
            }
            return table;
        }

        private static double Factorial(int n)
        {
            if (n <= 1) return 1;
            double f = 1;
            for (int i = 2; i <= n; i++) f *= i;
            return f;
        }
    }
}
