namespace SsoTemplateFileGenerator
{
    /// <summary>
    /// Evaluates Cartesian monomial basis vectors at a given wafer position.
    /// Coordinates are normalized by the wafer radius (150 mm) before evaluation
    /// so all basis values remain O(1), improving numerical conditioning.
    /// </summary>
    public static class CartesianPolynomials
    {
        private const double WaferRadiusMm = 150.0;

        /// <summary>
        /// Returns the combined (X-model, Y-model) basis vector of length 2*p,
        /// where p = number of monomials up to the given polynomial order k.
        /// Layout: [φ_x(x,y) | φ_y(x,y)]  where φ_x = φ_y = monomial vector.
        /// </summary>
        public static double[] Evaluate(double xMm, double yMm, int order)
        {
            double xn = xMm / WaferRadiusMm;
            double yn = yMm / WaferRadiusMm;

            var mono = Monomials(xn, yn, order);
            int p = mono.Length;

            // Combined model: [φ_x 0; 0 φ_y] applied to a single pos →
            // row vector: [φ(x,y) for X-params | φ(x,y) for Y-params]
            double[] basis = new double[2 * p];
            for (int i = 0; i < p; i++)
            {
                basis[i]     = mono[i]; // X direction
                basis[i + p] = mono[i]; // Y direction
            }
            return basis;
        }

        /// <summary>
        /// Returns all monomials x^a * y^b with a+b ≤ order, in graded lex order.
        /// Count = (order+1)*(order+2)/2.
        /// </summary>
        public static double[] Monomials(double xn, double yn, int order)
        {
            int count = (order + 1) * (order + 2) / 2;
            double[] result = new double[count];
            int idx = 0;
            for (int deg = 0; deg <= order; deg++)
                for (int a = deg; a >= 0; a--)
                    result[idx++] = Math.Pow(xn, a) * Math.Pow(yn, deg - a);
            return result;
        }

        /// <summary>Number of basis terms for a given order.</summary>
        public static int BasisCount(int order) => (order + 1) * (order + 2) / 2;
    }
}
