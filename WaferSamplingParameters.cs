namespace SsoTemplateFileGenerator
{
    public enum ShotMap
    {
        Full,
        Primary,
        Intermediate
    }

    public enum InterfieldModel
    {
        SixPar,
        Howa2,
        Howa3,
        Howa4,
        Howa5
    }

    public enum PolynomialBasis
    {
        Cartesian,
        Zernike
    }

    public enum IntrafieldModel
    {
        None,
        FirstOrder
    }

    public class WaferSamplingParameters
    {
        public ShotMap ShotMap { get; set; } = ShotMap.Primary;

        public string ShotMapLayerName => ShotMap switch
        {
            ShotMap.Primary      => "Primary",
            ShotMap.Intermediate => "Intermediate",
            _                    => "FULL"
        };

        public double EdgeClearanceMm { get; set; } = 10.0;
        public InterfieldModel InterfieldModel { get; set; } = InterfieldModel.Howa5;
        public PolynomialBasis PolynomialBasis { get; set; } = PolynomialBasis.Cartesian;
        public int TotalSamplingPoints { get; set; } = 80;
        public string RecipeName { get; set; } = string.Empty;

        /// <summary>Auto-derived from mark data; not set by the user directly.</summary>
        public IntrafieldModel IntrafieldModel { get; set; } = IntrafieldModel.None;

        /// <summary>
        /// Number of field positions to select across the wafer.
        /// Always equals TotalSamplingPoints: each selected field contributes exactly one
        /// measurement per mark type (cycling through unique intrafield positions when
        /// a mark type has multiple sites per field).
        /// </summary>
        public int NumFields => TotalSamplingPoints;

        /// <summary>Minimum fields required to fit the selected interfield model.</summary>
        public int MinFieldsRequired => InterfieldModel switch
        {
            InterfieldModel.SixPar => 3,
            InterfieldModel.Howa2  => 6,
            InterfieldModel.Howa3  => 10,
            InterfieldModel.Howa4  => 15,
            InterfieldModel.Howa5  => 21,
            _                      => 3
        };

        /// <summary>Number of polynomial basis terms for this model × basis combo.</summary>
        public int NumBasisTerms => (InterfieldModel, PolynomialBasis) switch
        {
            (InterfieldModel.SixPar, _)                          => 6,
            (InterfieldModel.Howa2,  PolynomialBasis.Cartesian)  => 12,
            (InterfieldModel.Howa2,  PolynomialBasis.Zernike)    => 12,
            (InterfieldModel.Howa3,  PolynomialBasis.Cartesian)  => 20,
            (InterfieldModel.Howa3,  PolynomialBasis.Zernike)    => 20,
            (InterfieldModel.Howa4,  PolynomialBasis.Cartesian)  => 30,
            (InterfieldModel.Howa4,  PolynomialBasis.Zernike)    => 30,
            (InterfieldModel.Howa5,  PolynomialBasis.Cartesian)  => 42,
            (InterfieldModel.Howa5,  PolynomialBasis.Zernike)    => 42,
            _                                                     => 6
        };

        /// <summary>Number of single-direction basis functions (NumBasisTerms / 2).</summary>
        public int NumBasisPerDirection => NumBasisTerms / 2;

        /// <summary>Polynomial order k for the selected model.</summary>
        public int PolynomialOrder => InterfieldModel switch
        {
            InterfieldModel.SixPar => 1,
            InterfieldModel.Howa2  => 2,
            InterfieldModel.Howa3  => 3,
            InterfieldModel.Howa4  => 4,
            InterfieldModel.Howa5  => 5,
            _                      => 1
        };

        /// <summary>Returns the OptimizedForModel XML string for the selected model and basis.</summary>
        public string OptimizedForModelString => (InterfieldModel, PolynomialBasis) switch
        {
            (InterfieldModel.SixPar, PolynomialBasis.Cartesian) => "6par",
            (InterfieldModel.SixPar, PolynomialBasis.Zernike)   => "Zernike1",
            (InterfieldModel.Howa2,  PolynomialBasis.Cartesian) => "Poly2",
            (InterfieldModel.Howa2,  PolynomialBasis.Zernike)   => "Zernike2",
            (InterfieldModel.Howa3,  PolynomialBasis.Cartesian) => "Poly3",
            (InterfieldModel.Howa3,  PolynomialBasis.Zernike)   => "Zernike3",
            (InterfieldModel.Howa4,  PolynomialBasis.Cartesian) => "Poly4",
            (InterfieldModel.Howa4,  PolynomialBasis.Zernike)   => "Zernike4",
            (InterfieldModel.Howa5,  PolynomialBasis.Cartesian) => "Poly5",
            (InterfieldModel.Howa5,  PolynomialBasis.Zernike)   => "Zernike5",
            _                                                    => "6par"
        };

        // ─────────────────────────────────────────────────────────────────────
        // Model-adaptive GA parameters
        // ─────────────────────────────────────────────────────────────────────

        /// <summary>GA population size, scaled to model complexity.</summary>
        public int GaPopulationSize => InterfieldModel switch
        {
            InterfieldModel.SixPar => 40,
            InterfieldModel.Howa2  => 50,
            InterfieldModel.Howa3  => 60,
            InterfieldModel.Howa4  => 70,
            InterfieldModel.Howa5  => 80,
            _                      => 60
        };

        /// <summary>Maximum GA generations, scaled to model complexity.</summary>
        public int GaMaxGenerations => InterfieldModel switch
        {
            InterfieldModel.SixPar => 40,
            InterfieldModel.Howa2  => 50,
            InterfieldModel.Howa3  => 60,
            InterfieldModel.Howa4  => 70,
            InterfieldModel.Howa5  => 80,
            _                      => 60
        };

        /// <summary>GA stagnation limit before early stopping.</summary>
        public int GaStagnationLimit => InterfieldModel switch
        {
            InterfieldModel.SixPar => 10,
            InterfieldModel.Howa2  => 12,
            InterfieldModel.Howa3  => 15,
            InterfieldModel.Howa4  => 18,
            InterfieldModel.Howa5  => 20,
            _                      => 15
        };

        /// <summary>
        /// Weight for spatial distribution penalty in the GA fitness function.
        /// Lower-order models get stronger distribution weight because the nMU
        /// landscape is smoother and easier to optimize, so spatial uniformity
        /// matters more for visual/practical quality.
        /// </summary>
        public double GaDistributionWeight => InterfieldModel switch
        {
            InterfieldModel.SixPar => 0.6,
            InterfieldModel.Howa2  => 0.5,
            InterfieldModel.Howa3  => 0.4,
            InterfieldModel.Howa4  => 0.4,
            InterfieldModel.Howa5  => 0.3,
            _                      => 0.4
        };

        /// <summary>
        /// Blends leverage-based Fedorov exchange with a nearest-neighbor spread bonus.
        /// 0.0 = pure D-optimal (best nMU, may cluster); 1.0 = pure spread (uniform, ignores nMU).
        /// Swap score = qC + SpreadWeight * (minDist / medianNNDist), accepting if score beats
        /// the current mark's score. A value of 0.2–0.4 reduces concentric clustering with
        /// minimal nMU penalty.
        /// </summary>
        public double SpreadWeight { get; set; } = 0.3;
    }
}
