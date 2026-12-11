// Copyright (c) PowerSharp contributors. Licensed under the MIT license.

// Deterministic exponential, natural logarithm and power (spec 04 section 6.6, FR-CORE-110, FR-CORE-111,
// FR-CORE-113, T04.02.02).
//
// The rules of DeterministicMath.Trig.cs apply: only IEEE 754 basic operations (+, -, *, /, comparison, conversion
// between double and integers), bit manipulation through BitConverter and integer arithmetic. No transcendental
// function of Math or MathF, no Math.FusedMultiplyAdd, no Math.Sqrt, no vector code. Exact products come from
// Dekker's algorithm (TwoProd) and exact sums from Knuth's TwoSum, both in DeterministicMath.Trig.cs. NaN results are
// the constant double.NaN.
//
// ALGORITHMS AND ERROR BOUNDS (U = unit in the last place of the exact result; the measured maxima are in the test
// project, DeterministicExpTests)
//
// Log (measured maximum 0.5000 U over 1 million random, 17,000 edge and 1 million grid arguments; analysis bound
// 0.5 U + 2^-13 U, because hi + lo is within 2^-67 relative before the final rounding; measured 2^-69.7)
//   LogCore returns log x as a double-double hi + lo with a relative error below 2^-67 (the power function needs it).
//   1. A subnormal x is multiplied by 2^54 (exact). x = 2^k z with z in [z0, 2 z0), z0 = 0.705078125, read from the
//      bits: t = bits(x) - bits(z0); k = t >> 52 (arithmetic), i = bits 45..51 of t, z = x 2^-k. The 128 intervals
//      of z are uniform in the bit pattern: width 2^-8 below 1 and 2^-7 above. Interval 75 is [1 - 2^-9, 1 + 2^-8),
//      the one that contains 1.
//   2. c = LogInvC[i] is the double nearest 2 / (a + b) for the interval [a, b), which minimizes max |z c - 1|; for
//      interval 75 it is exactly 1. Then r = z c - 1 is an exact double-double rh + rl (TwoProd gives z c = p + pe
//      exactly, p - 1 is exact by Sterbenz's lemma and TwoSum adds pe), and |r| < 2^-8 on every interval (the
//      tables test checks both ends of every interval).
//   3. log x = k ln2 + log(1/c) + log(1 + r). ln 2 = Ln2Hi + Ln2Lo with 42 bits in Ln2Hi, so k Ln2Hi is exact for
//      |k| < 2^11; log(1/c) = LogCHi[i] + LogCLo[i] (zero for interval 75, so x near 1 suffers no cancellation; for
//      k != 0 |log x| >= 0.34 and for other intervals |log x| >= 2^-9, so the table error 2^-107 is negligible).
//   4. log(1 + r) = r - r^2/2 + r^3 P(r) + rl (1 - rh), with P the Taylor polynomial 1/3 - r/4 + ... + r^6/9
//      (truncation below r^10/10, that is 2^-72 relative to r). rh^2 is an exact double-double (TwoProd), the large
//      terms k Ln2Hi, log(1/c), rh and -rh^2/2 are summed with TwoSum, and the small ones (|r^3 P| < 2^-17 |r|) are
//      added in double, each rounding below 2^-69 of the result. The final hi = s + lo rounds once.
//
// Exp (measured maximum 0.506 U over 1 million random and 50,000 edge arguments, 0.750 U for subnormal results;
// analysis bound 0.51 U, 0.76 U for subnormal results)
//   1. k = round(x 128 / ln2) (|k| < 2^18), x = k ln2/128 + r. ln2/128 = Ln2By128Hi + Ln2By128Lo with 35 bits in the
//      high part, so k Ln2By128Hi is exact and x - k Ln2By128Hi is exact by Sterbenz's lemma; the low part is
//      subtracted in double (error 2^-78), giving r = rh + rl with |r| <= ln2/256 (+ 2^-40).
//   2. e^r - 1 = rh + (rl + rh^2 (1/2 + rh/6 + rh^2/24 + rh^3/120 + rh^4/720)), Taylor of degree 6 (truncation
//      below |r|^7/5040 = 2^-72; the neglected rl rh is below 2^-70).
//   3. 2^(j/128) for j = k mod 128 comes from a double-double table, and s = T + (TLo + T (e^r - 1)) rounds once:
//      s is within 0.5 U + 2^-60 of 2^(j/128) e^r.
//   4. The result is s 2^m with m = k >> 7: one exact multiplication by a power of two, or two when 2^m is not a
//      normal double (m = 1024 overflows correctly; below 2^-1022 the subnormal rounding is a second rounding of s,
//      which bounds the error of subnormal results by 0.5 + 0.26 U).
//   x > 710 gives +infinity and x < -746 gives +0 directly; between those and the true thresholds the scaling
//   rounds to infinity, the subnormals or zero.
//
// Pow (measured maximum 0.506 U over 1 million random pairs, 19,000 edge pairs and 850,000 pairs of the sRGB and
// CIELAB exponents on [0, 1], 0.750 U for subnormal results; analysis bound 0.53 U, 0.78 U for subnormal results)
//   |x|^y = exp(y log|x|). log|x| = lh + ll from LogCore (relative error 2^-67), v = y lh exactly as the
//   double-double TwoProd(y, lh) plus y ll, so the absolute error of v is below 2^-67 |v| <= 2^-57.5 because |v|
//   is below 746 on every path that reaches the exponential; ExpCore takes the double-double v and its reduction
//   adds the low part to r. The error of v becomes a relative error of the result of at most 2^-57.5 (0.03 U).
//   |v| above the thresholds of Exp returns +infinity or +0 without computing the product exactly.
//
// COST (x64, tier-1 JIT, measured with a Stopwatch loop): Exp 13 ns (Math.Exp 5 ns), Log 21 ns (Math.Log 8 ns),
// Pow 39 to 46 ns (Math.Pow 22 to 23 ns).
//
// SPECIAL VALUES (IEEE 754 section 9.2 and ISO C Annex F)
//   exp(+-0) = 1, exp(+infinity) = +infinity, exp(-infinity) = +0, exp(NaN) = NaN.
//   log(+-0) = -infinity, log(1) = +0, log(+infinity) = +infinity, log(x < 0) = NaN, log(NaN) = NaN.
//   pow(x, +-0) = 1 for any x, even NaN; pow(+1, y) = 1 for any y, even NaN; otherwise a NaN argument gives NaN.
//   pow(+-0, y) is +-infinity for an odd integer y < 0, +infinity for other y < 0 (including -infinity), +-0 for an
//   odd integer y > 0 and +0 for other y > 0. pow(-1, +-infinity) = 1. pow(x, -infinity) is +infinity for |x| < 1
//   and +0 for |x| > 1; pow(x, +infinity) is +0 for |x| < 1 and +infinity for |x| > 1. pow(-infinity, y) is -0 for
//   an odd integer y < 0, +0 for other y < 0, -infinity for an odd integer y > 0 and +infinity for other y > 0;
//   pow(+infinity, y) is +0 for y < 0 and +infinity for y > 0. pow(x, y) is NaN for a finite x < 0 and a finite
//   non-integer y. A negative x with an integer y gives |x|^y with the sign of x for odd y; pow(-1, y) is exactly
//   +-1 for every integer y.
//
// CONSTANTS
//   Derived for PowerSharp with System.Numerics.BigInteger fixed-point arithmetic at 480 fraction bits (ln 2 from
//   2 atanh(1/3), log from the atanh series, exp from its Taylor series): the tables 2^(j/128), 1/c and log(1/c),
//   and the split constants of ln 2 and ln2/128. Every double-double is the nearest double plus the nearest double
//   to the remainder. The polynomial coefficients are Taylor coefficients 1/n and 1/n! rounded to double. The test
//   project recomputes every table entry with its own BigInteger reference (HighPrecisionExp) and compares. The
//   decimal literals have 21 significant digits, so each parses to the exact double that was derived.
using System;

namespace PowerSharp.Primitives.Geometry;

public static partial class DeterministicMath
{
    /// <summary>Computes e raised to a power.</summary>
    /// <param name="x">The exponent.</param>
    /// <returns>
    /// e^<paramref name="x"/>, within 1 ULP of the exact value (0.51 ULP for normal results, 0.76 ULP for subnormal
    /// ones). 1 for positive or negative zero, +infinity for +infinity and for <paramref name="x"/> above about
    /// 709.78, +0 for -infinity and for <paramref name="x"/> below about -745.13, and NaN for NaN.
    /// </returns>
    public static double Exp(double x)
    {
        if (!(x <= ExpOverflowBound))
        {
            return double.IsNaN(x) ? double.NaN : double.PositiveInfinity;
        }

        if (x < ExpUnderflowBound)
        {
            return 0.0;
        }

        return ExpCore(x, 0.0);
    }

    /// <summary>Computes the natural (base e) logarithm of a value.</summary>
    /// <param name="x">The value.</param>
    /// <returns>
    /// The natural logarithm, within 1 ULP of the exact value (0.5001 ULP by analysis). -infinity for positive or negative
    /// zero, +0 for 1, +infinity for +infinity, and NaN for negative values and NaN.
    /// </returns>
    public static double Log(double x)
    {
        if (!(x > 0.0))
        {
            return x == 0.0 ? double.NegativeInfinity : double.NaN;
        }

        if (x > double.MaxValue)
        {
            return double.PositiveInfinity;
        }

        return LogCore(x, out _);
    }

    /// <summary>Computes a value raised to a power.</summary>
    /// <param name="x">The base.</param>
    /// <param name="y">The exponent.</param>
    /// <returns>
    /// <paramref name="x"/>^<paramref name="y"/>, within 1 ULP of the exact value (0.53 ULP for normal results),
    /// with the special values of IEEE 754 section 9.2 and ISO C Annex F: 1 when <paramref name="y"/> is zero or
    /// <paramref name="x"/> is 1 (even with a NaN operand), NaN for a negative finite base and a finite non-integer
    /// exponent, and the signed zeros and infinities of the C standard for zero and infinite operands.
    /// </returns>
    public static double Pow(double x, double y)
    {
        if (y == 0.0 || x == 1.0)
        {
            return 1.0;
        }

        if (double.IsNaN(x) || double.IsNaN(y))
        {
            return double.NaN;
        }

        double ax = Math.Abs(x);
        if (double.IsInfinity(y))
        {
            if (ax == 1.0)
            {
                return 1.0;
            }

            return (ax > 1.0) == (y > 0.0) ? double.PositiveInfinity : 0.0;
        }

        int kind = IntegerKind(y);
        bool negate = double.IsNegative(x) && kind == OddInteger;
        double r;
        if (ax == 0.0)
        {
            r = y < 0.0 ? double.PositiveInfinity : 0.0;
        }
        else if (ax > double.MaxValue)
        {
            r = y < 0.0 ? 0.0 : double.PositiveInfinity;
        }
        else if (x < 0.0 && kind == NotInteger)
        {
            return double.NaN;
        }
        else if (ax == 1.0)
        {
            r = 1.0;
        }
        else
        {
            double lh = LogCore(ax, out double ll);
            double vh = y * lh;
            if (vh > ExpOverflowBound)
            {
                r = double.PositiveInfinity;
            }
            else if (vh < ExpUnderflowBound)
            {
                r = 0.0;
            }
            else
            {
                // |y| < 2^63 here (|lh| >= 2^-53), so the Dekker product cannot overflow.
                double ph = TwoProd(y, lh, out double pe);
                r = ExpCore(ph, pe + (y * ll));
            }
        }

        return negate ? -r : r;
    }

    // ---- Kernels ------------------------------------------------------------------------------------------------

    /// <summary>
    /// log x for a positive finite x as a double-double: the return value is the correctly rounded sum hi + lo and
    /// <paramref name="lo"/> the low part; the relative error of hi + lo is below 2^-67. See the file header.
    /// </summary>
    internal static double LogCore(double x, out double lo)
    {
        ulong bits = BitConverter.DoubleToUInt64Bits(x);
        int k = 0;
        if (bits < MinNormalBits)
        {
            bits = BitConverter.DoubleToUInt64Bits(x * TwoTo54);
            k = -54;
        }

        ulong t = bits - LogOffsetBits;
        int i = (int)((t >> 45) & 127UL);
        k += (int)((long)t >> 52);
        double z = BitConverter.UInt64BitsToDouble(bits - (t & 0xFFF0000000000000UL));

        // r = z c - 1 exactly as rh + rl.
        double p = TwoProd(z, LogInvC[i], out double pe);
        double rh = TwoSum(p - 1.0, pe, out double rl);

        // The large terms, summed exactly.
        double kd = k;
        double s1 = TwoSum(kd * Ln2Hi, LogCHi[i], out double e1);
        double s2 = TwoSum(s1, rh, out double e2);
        double sq = TwoProd(rh, rh, out double sqLo);
        double s3 = TwoSum(s2, -0.5 * sq, out double e3);

        // The small terms: r^3 P(r), the low parts and the rounding errors of the sums.
        double poly = LogP3 + (rh * (LogP4 + (rh * (LogP5 + (rh * (LogP6 + (rh * (LogP7 + (rh * (LogP8 + (rh * LogP9)))))))))));
        double cube = (rh * sq) * poly;
        double small = ((kd * Ln2Lo) + LogCLo[i]) + ((e1 + e2) + e3) + ((rl * (1.0 - rh)) - (0.5 * sqLo)) + cube;
        double hi = s3 + small;
        lo = small - (hi - s3);
        return hi;
    }

    /// <summary>
    /// e^(xh + xl) for xh in [-746, 710] and |xl| at most 2^-40, rounded once (twice for subnormal results). See the
    /// file header.
    /// </summary>
    internal static double ExpCore(double xh, double xl)
    {
        double kd = xh * InvLn2By128;
        int k = (int)(kd < 0.0 ? kd - 0.5 : kd + 0.5);
        double kk = k;
        double a = xh - (kk * Ln2By128Hi);
        double b = xl - (kk * Ln2By128Lo);
        double rh = TwoSum(a, b, out double rl);
        double z = rh * rh;
        double poly = 0.5 + (rh * (ExpC3 + (rh * (ExpC4 + (rh * (ExpC5 + (rh * ExpC6)))))));
        double expm1 = rh + (rl + (z * poly));
        int j = k & 127;
        int m = k >> 7;
        double tHi = ExpTableHi[j];
        double s = tHi + (ExpTableLo[j] + (tHi * expm1));
        if (m > 1023)
        {
            return (s * PowerOfTwo(1023)) * PowerOfTwo(m - 1023);
        }

        if (m < -1022)
        {
            return (s * PowerOfTwo(m + 64)) * TwoToMinus64;
        }

        return s * PowerOfTwo(m);
    }

    /// <summary>Classifies a finite non-zero double as <see cref="NotInteger"/>, <see cref="OddInteger"/> or <see cref="EvenInteger"/>.</summary>
    internal static int IntegerKind(double y)
    {
        ulong bits = BitConverter.DoubleToUInt64Bits(y);
        int exponentField = (int)((bits >> 52) & 0x7FFUL);
        int e = exponentField - 1075;
        if (e >= 1)
        {
            return EvenInteger;
        }

        if (exponentField == 0 || e < -52)
        {
            return NotInteger;
        }

        ulong mantissa = (bits & 0xFFFFFFFFFFFFFUL) | (1UL << 52);
        if (e == 0)
        {
            return (mantissa & 1UL) != 0 ? OddInteger : EvenInteger;
        }

        int shift = -e;
        if ((mantissa & ((1UL << shift) - 1UL)) != 0)
        {
            return NotInteger;
        }

        return ((mantissa >> shift) & 1UL) != 0 ? OddInteger : EvenInteger;
    }

    // ---- Thresholds and scale factors ---------------------------------------------------------------------------

    /// <summary>Exponents above this give +infinity directly (e^710 is beyond the largest double).</summary>
    internal const double ExpOverflowBound = 710.0;

    /// <summary>Exponents below this give +0 directly (e^-746 is below half the smallest subnormal).</summary>
    internal const double ExpUnderflowBound = -746.0;

    /// <summary>The bit pattern of the smallest positive normal double, 2^-1022.</summary>
    internal const ulong MinNormalBits = 0x0010000000000000UL;

    /// <summary>2^54, the exact scale of subnormal arguments of the logarithm.</summary>
    internal const double TwoTo54 = 18014398509481984.0;

    /// <summary>2^-64.</summary>
    internal const double TwoToMinus64 = 5.42101086242752217004E-20;

    /// <summary>The bit pattern of z0 = 0.705078125, the start of the reduced range [z0, 2 z0) of the logarithm.</summary>
    internal const ulong LogOffsetBits = 0x3FE6900000000000UL;

    /// <summary>The result of <see cref="IntegerKind"/> for a value that is not an integer.</summary>
    internal const int NotInteger = 0;

    /// <summary>The result of <see cref="IntegerKind"/> for an odd integer.</summary>
    internal const int OddInteger = 1;

    /// <summary>The result of <see cref="IntegerKind"/> for an even integer (every double of magnitude 2^53 or more).</summary>
    internal const int EvenInteger = 2;

    // ---- ln 2 and ln2 / 128 as split constants --------------------------------------------------------------------

    /// <summary>The leading 42 bits of ln 2 (k * Ln2Hi is exact for |k| &lt; 2^11).</summary>
    internal const double Ln2Hi = 6.93147180559890330187E-1;

    /// <summary>ln 2 minus <see cref="Ln2Hi"/>, rounded to double.</summary>
    internal const double Ln2Lo = 5.49792301870837115524E-14;

    /// <summary>The leading 35 bits of ln2 / 128 (k * Ln2By128Hi is exact for |k| &lt; 2^18).</summary>
    internal const double Ln2By128Hi = 5.41521234799802186899E-3;

    /// <summary>ln2 / 128 minus <see cref="Ln2By128Hi"/>, rounded to double.</summary>
    internal const double Ln2By128Lo = 1.26550860833254384744E-13;

    /// <summary>128 / ln 2 rounded to double.</summary>
    internal const double InvLn2By128 = 1.84664965233787313537E+2;

    // ---- Exponential kernel: e^r - 1 = r + r^2 (1/2 + r C3 + r^2 C4 + r^3 C5 + r^4 C6), Taylor coefficients 1/n! ------

    internal const double ExpC3 = 1.66666666666666657415E-1;
    internal const double ExpC4 = 4.16666666666666643537E-2;
    internal const double ExpC5 = 8.33333333333333321769E-3;
    internal const double ExpC6 = 1.38888888888888894189E-3;

    // ---- Logarithm kernel: log(1 + r) = r - r^2 / 2 + r^3 (P3 + P4 r + ... + P9 r^6), Taylor coefficients (-1)^(n+1) / n

    internal const double LogP3 = 3.33333333333333314830E-1;
    internal const double LogP4 = -2.5E-1;
    internal const double LogP5 = 2.00000000000000011102E-1;
    internal const double LogP6 = -1.66666666666666657415E-1;
    internal const double LogP7 = 1.42857142857142849213E-1;
    internal const double LogP8 = -1.25E-1;
    internal const double LogP9 = 1.11111111111111104943E-1;

    /// <summary>The high parts of 2^(j / 128) for j = 0..127.</summary>
    internal static ReadOnlySpan<double> ExpTableHi =>
    [
        1.00000000000000000000E+0,
        1.00542990111280272636E+0,
        1.01088928605170047526E+0,
        1.01637831491095309566E+0,
        1.02189714865411662714E+0,
        1.02744594911876374610E+0,
        1.03302487902122841490E+0,
        1.03863410196137873065E+0,
        1.04427378242741375480E+0,
        1.04994408580068721015E+0,
        1.05564517836055715705E+0,
        1.06137722728926209292E+0,
        1.06714040067682369717E+0,
        1.07293486752597555522E+0,
        1.07876079775711986031E+0,
        1.08461836221330920615E+0,
        1.09050773266525768967E+0,
        1.09642908181637688259E+0,
        1.10238258330784089090E+0,
        1.10836841172367872588E+0,
        1.11438674259589243221E+0,
        1.12043775240960674644E+0,
        1.12652161860824184814E+0,
        1.13263851959871919561E+0,
        1.13878863475669156458E+0,
        1.14497214443180417298E+0,
        1.15118922995298267331E+0,
        1.15744007363375112085E+0,
        1.16372485877757747552E+0,
        1.17004376968325018993E+0,
        1.17639699165028122074E+0,
        1.18278471098434101449E+0,
        1.18920711500272102690E+0,
        1.19566439203982732842E+0,
        1.20215673145270307565E+0,
        1.20868432362658162482E+0,
        1.21524735998046895524E+0,
        1.22184603297275762301E+0,
        1.22848053610687002468E+0,
        1.23515106393693341325E+0,
        1.24185781207348400201E+0,
        1.24860097718920481924E+0,
        1.25538075702469109629E+0,
        1.26219735039425073886E+0,
        1.26905095719173321989E+0,
        1.27594177839639200123E+0,
        1.28287001607877826359E+0,
        1.28983587340666572274E+0,
        1.29683955465100964055E+0,
        1.30388126519193581210E+0,
        1.31096121152476441374E+0,
        1.31807960126606404927E+0,
        1.32523664315974132322E+0,
        1.33243254708316150037E+0,
        1.33966752405330291609E+0,
        1.34694178623294580355E+0,
        1.35425554693689265129E+0,
        1.36160902063822475405E+0,
        1.36900242297459051599E+0,
        1.37643597075453016920E+0,
        1.38390988196383202258E+0,
        1.39142437577192623621E+0,
        1.39897967253831123635E+0,
        1.40657599381901543545E+0,
        1.41421356237309514547E+0,
        1.42189260216916557589E+0,
        1.42961333839197002327E+0,
        1.43737599744898236764E+0,
        1.44518080697704665027E+0,
        1.45302799584905262265E+0,
        1.46091779418064704466E+0,
        1.46885043333698184220E+0,
        1.47682614593949934623E+0,
        1.48484516587275239274E+0,
        1.49290772829126483501E+0,
        1.50101406962642558440E+0,
        1.50916442759342284141E+0,
        1.51735904119821474190E+0,
        1.52559815074453841710E+0,
        1.53388199784095591305E+0,
        1.54221082540794074411E+0,
        1.55058487768499997372E+0,
        1.55900440023783692922E+0,
        1.56746963996555299659E+0,
        1.57598084510788649659E+0,
        1.58453826525249374946E+0,
        1.59314215134226699888E+0,
        1.60179275568269341434E+0,
        1.61049033194925428347E+0,
        1.61923513519486372836E+0,
        1.62802742185734783398E+0,
        1.63686744976696441078E+0,
        1.64575547815396494578E+0,
        1.65469176765619430114E+0,
        1.66367658032673637614E+0,
        1.67271017964159662839E+0,
        1.68179283050742900407E+0,
        1.69092479926930527867E+0,
        1.70010635371852347753E+0,
        1.70933776310046292579E+0,
        1.71861929812247793414E+0,
        1.72795123096183766975E+0,
        1.73733383527370621735E+0,
        1.74676738619916904760E+0,
        1.75625216037329945351E+0,
        1.76578843593327272643E+0,
        1.77537649252652118825E+0,
        1.78501661131893496481E+0,
        1.79470907500310716820E+0,
        1.80445416780662393208E+0,
        1.81425217550039885595E+0,
        1.82410338540705341259E+0,
        1.83400808640934243066E+0,
        1.84396656895862598446E+0,
        1.85397912508338547077E+0,
        1.86404604839778897940E+0,
        1.87416763411029996256E+0,
        1.88434417903233453195E+0,
        1.89457598158696560731E+0,
        1.90486334181767413831E+0,
        1.91520656139714740007E+0,
        1.92560594363612502811E+0,
        1.93606179349229434727E+0,
        1.94657441757923321823E+0,
        1.95714412417540017941E+0,
        1.96777122323317588126E+0,
        1.97845602638795092787E+0,
        1.98919884696726634310E+0,
    ];

    /// <summary>The low parts of 2^(j / 128) for j = 0..127.</summary>
    internal static ReadOnlySpan<double> ExpTableLo =>
    [
        0.0,
        9.49918653545503175702E-17,
        -1.52347786033685771763E-17,
        -5.77217007319966002766E-17,
        5.10922502897344389359E-17,
        -4.95607417464537044048E-17,
        7.60083887402708848935E-18,
        5.99627378885251061843E-17,
        8.55188970553796489217E-17,
        5.59293784812700258637E-17,
        1.75932573877209198414E-18,
        -1.19735370853656575649E-17,
        -7.89985396684158212226E-17,
        -3.83966884335882380671E-18,
        -6.65666043605659260344E-17,
        3.16615284581634611576E-17,
        -3.04678207981247114697E-17,
        -5.91993348444931582405E-17,
        5.26603687157069438656E-17,
        -8.78681384518052661558E-17,
        1.04102784568455709549E-16,
        -6.20108590655417874998E-17,
        5.16585675879545673703E-17,
        3.23735616673800026374E-17,
        8.91281267602540777782E-17,
        4.64128989217001065651E-17,
        3.25071021886382721198E-17,
        -9.12387123113440028710E-17,
        3.82920483692409349872E-17,
        -1.84774420179000469438E-18,
        5.55420325421807896277E-17,
        1.54297543007907605845E-17,
        3.98201523146564611098E-17,
        4.61660367048148139743E-17,
        6.64498149925230124489E-17,
        -4.74672594522898409739E-17,
        -7.71263069268148813091E-17,
        -1.06110212114026911612E-16,
        -1.89878163130252995312E-17,
        -1.07552443443078413783E-16,
        4.65802759183693679123E-17,
        -8.26181099902196355046E-17,
        -6.71138982129687841853E-18,
        -3.08446488747384646530E-17,
        2.66793213134218609523E-18,
        9.91543024421429032951E-17,
        1.71359491824356096814E-17,
        8.94925753089759172195E-17,
        2.53825027948883149593E-17,
        8.64767559826787117946E-17,
        -7.18153613551945385697E-17,
        -5.45795582714915350249E-17,
        -2.85873121003886137327E-17,
        -5.10158663091674395949E-17,
        8.92728259483173198426E-17,
        3.22406510125467916913E-17,
        7.70094837980298946162E-17,
        1.53378766127066804593E-18,
        9.59379791911884877256E-17,
        -6.89858893587180104162E-17,
        -6.77051165879478628716E-17,
        -4.90617486528898932451E-17,
        -9.61421320905132307233E-17,
        7.03491481213642218800E-18,
        -9.66729331345291345105E-17,
        -1.60778289158902441338E-17,
        -1.20316424890536551792E-17,
        -4.20403401646755661225E-17,
        -3.02375813499398731940E-17,
        -5.77994860939610610226E-17,
        -5.60037718607521580013E-17,
        8.46588275653362760830E-17,
        -3.48399455689279579579E-17,
        1.07800867644074807559E-16,
        1.41929201542840357707E-17,
        -6.41376727579023503859E-17,
        -1.01645532775429503911E-16,
        -4.30869947204334080070E-17,
        -1.10249417123425609363E-16,
        8.87522684443844614135E-17,
        7.94983480969762085616E-17,
        -1.46007065906893851791E-17,
        3.78120705335752750188E-17,
        -1.03520617688497219883E-16,
        -1.01369164712783039808E-17,
        -1.93377170345857029304E-17,
        -1.00944065423119637216E-16,
        -6.05491745352778434252E-17,
        2.47071925697978878522E-17,
        2.09413341542290924068E-17,
        -6.71295508470708408630E-17,
        7.69832507131987557450E-17,
        -1.01256799136747726038E-16,
        9.64329430319602866139E-17,
        5.89099269671309967045E-17,
        -5.47671596459956307616E-17,
        8.19901002058149652013E-17,
        -9.66967147439488016590E-17,
        -8.02371937039770024589E-18,
        -9.86877945663293107628E-17,
        -1.85138041826311098821E-17,
        -1.07509818612046424459E-16,
        3.16438929929295694659E-17,
        -1.07522904835075145042E-16,
        2.96014069544887330703E-17,
        9.46131501808326786660E-17,
        6.42973179655657203396E-17,
        1.53304001210313138184E-17,
        1.82274584279120867698E-17,
        -5.17722240879331788328E-17,
        -9.96953153892034881983E-17,
        -1.01596278622770830650E-16,
        3.28310722424562720351E-17,
        -5.93974202694996455028E-17,
        9.76188749072759353840E-17,
        6.54091268062057171050E-17,
        -6.12276341300414256164E-17,
        -8.22659312553371090551E-17,
        3.40340353521652967060E-17,
        6.53385751471827862895E-17,
        -1.06199460561959626376E-16,
        -9.91496376969374092749E-17,
        1.03323859606763257448E-16,
        6.81102234953387718436E-17,
        8.96076779103666776760E-17,
        -1.03149280115311315109E-16,
        4.03887531092781665750E-17,
        8.20513263836919941553E-18,
    ];

    /// <summary>
    /// The reciprocals c of the logarithm reduction, one per interval of z (see the file header): the double nearest
    /// 2 / (a + b) for the interval [a, b), and exactly 1 for interval 75, which contains 1.
    /// </summary>
    internal static ReadOnlySpan<double> LogInvC =>
    [
        1.41436464088397784167E+0,
        1.40659340659340670321E+0,
        1.39890710382513661081E+0,
        1.39130434782608691791E+0,
        1.38378378378378386060E+0,
        1.37634408602150548617E+0,
        1.36898395721925125734E+0,
        1.36170212765957443501E+0,
        1.35449735449735442216E+0,
        1.34736842105263154856E+0,
        1.34031413612565453164E+0,
        1.33333333333333325932E+0,
        1.32642487046632129299E+0,
        1.31958762886597935626E+0,
        1.31282051282051281937E+0,
        1.30612244897959173251E+0,
        1.29949238578680192902E+0,
        1.29292929292929303919E+0,
        1.28643216080402011947E+0,
        1.28000000000000002665E+0,
        1.27363184079601987619E+0,
        1.26732673267326734212E+0,
        1.26108374384236454624E+0,
        1.25490196078431370807E+0,
        1.24878048780487804770E+0,
        1.24271844660194163978E+0,
        1.23671497584541056902E+0,
        1.23076923076923083755E+0,
        1.22488038277511956942E+0,
        1.21904761904761915758E+0,
        1.21327014218009487934E+0,
        1.20754716981132070863E+0,
        1.20187793427230049659E+0,
        1.19626168224299056497E+0,
        1.19069767441860463464E+0,
        1.18518518518518511939E+0,
        1.17972350230414746441E+0,
        1.17431192660550465234E+0,
        1.16894977168949765201E+0,
        1.16363636363636357984E+0,
        1.15837104072398200394E+0,
        1.15315315315315314315E+0,
        1.14798206278026904137E+0,
        1.14285714285714279370E+0,
        1.13777777777777777679E+0,
        1.13274336283185839136E+0,
        1.12775330396475781392E+0,
        1.12280701754385958679E+0,
        1.11790393013100430863E+0,
        1.11304347826086957873E+0,
        1.10822510822510822415E+0,
        1.10344827586206895020E+0,
        1.09871244635193132666E+0,
        1.09401709401709412717E+0,
        1.08936170212765959242E+0,
        1.08474576271186440302E+0,
        1.08016877637130792600E+0,
        1.07563025210084028949E+0,
        1.07112970711297061932E+0,
        1.06666666666666665186E+0,
        1.06224066390041493868E+0,
        1.05785123966942151696E+0,
        1.05349794238683136527E+0,
        1.04918032786885251362E+0,
        1.04489795918367356364E+0,
        1.04065040650406515077E+0,
        1.03643724696356276382E+0,
        1.03225806451612900361E+0,
        1.02811244979919669262E+0,
        1.02400000000000002132E+0,
        1.01992031872509958390E+0,
        1.01587301587301581662E+0,
        1.01185770750988135447E+0,
        1.00787401574803148208E+0,
        1.00392156862745096646E+0,
        1.00000000000000000000E+0,
        9.92248062015503862199E-1,
        9.84615384615384670042E-1,
        9.77099236641221335908E-1,
        9.69696969696969723884E-1,
        9.62406015037593931538E-1,
        9.55223880597014907146E-1,
        9.48148148148148184333E-1,
        9.41176470588235281056E-1,
        9.34306569343065662636E-1,
        9.27536231884057982278E-1,
        9.20863309352518033535E-1,
        9.14285714285714257166E-1,
        9.07801418439716290010E-1,
        9.01408450704225372441E-1,
        8.95104895104895104119E-1,
        8.88888888888888839546E-1,
        8.82758620689655160163E-1,
        8.76712328767123239004E-1,
        8.70748299319727858681E-1,
        8.64864864864864912875E-1,
        8.59060402684563739761E-1,
        8.53333333333333388104E-1,
        8.47682119205298012510E-1,
        8.42105263157894690096E-1,
        8.36601307189542509057E-1,
        8.31168831168831223621E-1,
        8.25806451612903225090E-1,
        8.20512820512820484353E-1,
        8.15286624203821697066E-1,
        8.10126582278481000010E-1,
        8.05031446540880546436E-1,
        8.00000000000000044409E-1,
        7.95031055900621064225E-1,
        7.90123456790123412929E-1,
        7.85276073619631920231E-1,
        7.80487804878048807566E-1,
        7.75757575757575756903E-1,
        7.71084337349397630490E-1,
        7.66467065868263519590E-1,
        7.61904761904761862468E-1,
        7.57396449704141994097E-1,
        7.52941176470588224845E-1,
        7.48538011695906391196E-1,
        7.44186046511627896649E-1,
        7.39884393063583778449E-1,
        7.35632183908045966803E-1,
        7.31428571428571427937E-1,
        7.27272727272727292913E-1,
        7.23163841807909602011E-1,
        7.19101123595505598018E-1,
        7.15083798882681587195E-1,
        7.11111111111111138250E-1,
    ];

    /// <summary>The high parts of log(1 / c) = -log(<see cref="LogInvC"/>[i]).</summary>
    internal static ReadOnlySpan<double> LogCHi =>
    [
        -3.46680413213736660083E-1,
        -3.41170757402767199640E-1,
        -3.35691291638141542375E-1,
        -3.30241686870576811597E-1,
        -3.24821619401237715596E-1,
        -3.19430770766361282753E-1,
        -3.14068827624975788204E-1,
        -3.08735481649613230370E-1,
        -3.03430429419920044687E-1,
        -2.98153372319076293007E-1,
        -2.92904016432932678971E-1,
        -2.87682072451780845856E-1,
        -2.82487255574676965342E-1,
        -2.77319285416234351249E-1,
        -2.72177885915815653828E-1,
        -2.67062785249045142599E-1,
        -2.61973715741573909277E-1,
        -2.56910413785027325062E-1,
        -2.51872619755070081826E-1,
        -2.46860077931525812023E-1,
        -2.41872536420486700104E-1,
        -2.36909747078357740824E-1,
        -2.31971465437775165030E-1,
        -2.27057450635346075307E-1,
        -2.22167465341154307668E-1,
        -2.17301275689981310268E-1,
        -2.12458651214193355861E-1,
        -2.07639364778244545073E-1,
        -2.02843192514751441413E-1,
        -1.98069913762093874343E-1,
        -1.93319311003496058232E-1,
        -1.88591169807549974280E-1,
        -1.83885278770137383653E-1,
        -1.79201429457710920135E-1,
        -1.74539416351899651092E-1,
        -1.69899036795397417876E-1,
        -1.65280090939102924930E-1,
        -1.60682381690473524705E-1,
        -1.56105714663061612146E-1,
        -1.51549898127200877163E-1,
        -1.47014742961809746769E-1,
        -1.42500062607283012328E-1,
        -1.38005673019443692029E-1,
        -1.33531392624522571300E-1,
        -1.29077042275142356287E-1,
        -1.24642445207276589270E-1,
        -1.20227426998159886429E-1,
        -1.15831815525121645249E-1,
        -1.11455440925322779577E-1,
        -1.07098135556367116128E-1,
        -1.02759733957768939483E-1,
        -9.84400728132525104641E-2,
        -9.41389909138619085383E-2,
        -8.98563291218611448485E-2,
        -8.55919303354035349019E-2,
        -8.13456394539524008103E-2,
        -7.71173033444312039375E-2,
        -7.29067708080877313614E-2,
        -6.87138925480517276378E-2,
        -6.45385211375711642656E-2,
        -6.03805109889074820284E-2,
        -5.62397183228761088358E-2,
        -5.21160011390141009180E-2,
        -4.80092191863606618241E-2,
        -4.39192339348355789697E-2,
        -3.98459085471997778716E-2,
        -3.57891078515852889552E-2,
        -3.17486983145802703632E-2,
        -2.77245480148547683574E-2,
        -2.37165266173160645125E-2,
        -1.97245053477785731166E-2,
        -1.57483569681391120942E-2,
        -1.17879557520421725941E-2,
        -7.84317746102587871893E-3,
        -3.91389932113631478644E-3,
        0.0,
        7.78214044205496283807E-3,
        1.55041865359651989675E-2,
        2.31670592815344175697E-2,
        3.07716586667536595723E-2,
        3.83188643021366570629E-2,
        4.58095360312942220804E-2,
        5.32445145188122428981E-2,
        6.06246218164348538160E-2,
        6.79506619085077784304E-2,
        7.52234212375875177514E-2,
        8.24436692110745439344E-2,
        8.96121586896871658023E-2,
        9.67296264585511406109E-2,
        1.03796793681643545471E-1,
        1.10814366340290113011E-1,
        1.17783035656383511247E-1,
        1.24703478500957254393E-1,
        1.31576357788719316977E-1,
        1.38402322859119186749E-1,
        1.45182009844497833528E-1,
        1.51916042025841996344E-1,
        1.58605030176638517325E-1,
        1.65249572895307172971E-1,
        1.71850256926659283874E-1,
        1.78407657472818254041E-1,
        1.84922338494011934129E-1,
        1.91394852999629466739E-1,
        1.97825743329919923053E-1,
        2.04215541428690833259E-1,
        2.10564769107349641919E-1,
        2.16873938300614299557E-1,
        2.23143551314209709346E-1,
        2.29374101064845903331E-1,
        2.35566071312766966983E-1,
        2.41719936887145131488E-1,
        2.47836163904581213702E-1,
        2.53915209980963452185E-1,
        2.59957524436925990763E-1,
        2.65963548497137880489E-1,
        2.71933715483641813560E-1,
        2.77868451003456307102E-1,
        2.83768173130644618674E-1,
        2.89633292583042711854E-1,
        2.95464212893835898033E-1,
        3.01261330578161845573E-1,
        3.07025035294911874395E-1,
        3.12755710003896902904E-1,
        3.18453731118534588695E-1,
        3.24119468654211984049E-1,
        3.29753286372468035204E-1,
        3.35355541921137811912E-1,
        3.40926586970593192838E-1,
    ];

    /// <summary>The low parts of log(1 / c) = -log(<see cref="LogInvC"/>[i]).</summary>
    internal static ReadOnlySpan<double> LogCLo =>
    [
        -2.67824200913148001247E-17,
        -3.18461512509562061039E-18,
        8.05113475836968616755E-18,
        -1.69272539781450540664E-17,
        3.71625566286359503770E-18,
        -2.56403855209401075075E-17,
        -4.70898877111331193128E-18,
        -1.50258364824344254601E-17,
        4.15125854010399346076E-18,
        -1.57527873691006713408E-17,
        1.57672734596756991754E-17,
        -2.60716061644256366790E-17,
        4.56227095926569756273E-18,
        2.65272422915800092557E-17,
        -1.85931826248192491597E-17,
        -2.38961072402623566701E-17,
        1.87814481027729887648E-17,
        9.92419178127068058414E-19,
        -1.28467092605656825779E-17,
        -6.67853981357645102299E-18,
        -5.08668806220650311797E-18,
        1.36442709859514482532E-17,
        1.07055525113004312625E-17,
        4.32637204507596832380E-18,
        1.16645646547559127537E-17,
        1.85260170657731631234E-18,
        1.82489742082885978938E-18,
        -1.20532432166861274083E-17,
        9.17756000170111601670E-18,
        -1.06817373863686635394E-17,
        2.30845358880008729299E-18,
        -9.91507054057114435041E-18,
        -1.51192377141417005530E-18,
        2.11140007497439101642E-18,
        -1.22944839164043240308E-17,
        4.86800876443908620158E-19,
        1.49359309318040231127E-18,
        3.65018355304783865781E-18,
        1.28069703309328633207E-17,
        -1.21058532723687870473E-17,
        -1.60458498091780033195E-18,
        -9.15557000151912889882E-18,
        -9.92767306686580325659E-18,
        3.66445766366008628505E-18,
        1.38083350613742695420E-17,
        5.80891267894097148472E-18,
        -6.70342938502803468926E-18,
        -4.33848436980809441483E-18,
        4.72238293683800525353E-18,
        3.47177451613586748987E-18,
        5.57499260454908449424E-18,
        4.43900963367513587656E-18,
        1.97206640995798672778E-18,
        -2.84207093558464987546E-18,
        4.50583027385809408975E-18,
        -1.60762940397755554875E-18,
        -1.69807412553821340898E-18,
        -5.83620407430487111323E-18,
        5.13196650209005490687E-18,
        6.47048666169293299742E-18,
        1.28960199935256421753E-18,
        3.28351498056056167613E-18,
        -2.44509117429226418196E-18,
        2.03035661722439506662E-18,
        -1.76235527000462532305E-18,
        1.39482420433840639213E-18,
        -7.28462277929429251331E-19,
        -3.03822630846808540247E-18,
        -1.69366346705862753165E-19,
        1.57742434886682164279E-18,
        1.34459798631675131539E-18,
        -1.00215786305289582630E-18,
        -2.20815466679659899294E-19,
        -2.76470815412490282819E-19,
        -4.28089862306812459247E-19,
        0.0,
        -1.28191791233437487363E-20,
        -3.27832102289241372219E-19,
        -3.09592755217926186014E-19,
        1.04317320290059716569E-18,
        -2.35799615735128457616E-18,
        1.68236390497450161436E-19,
        1.80387113497995184903E-18,
        2.64240259387269341816E-18,
        3.92395630386924840874E-18,
        -4.19588072031643362267E-18,
        -4.70790308204685383173E-18,
        -1.95736598171109934521E-18,
        -4.02918670058261056999E-18,
        -3.19589322261744496095E-18,
        2.05111008081405265054E-18,
        -1.19716857475936618919E-18,
        -4.65226096364966240178E-18,
        1.11230008797295895707E-17,
        -1.37668191963989476383E-17,
        8.24241878302247693037E-18,
        4.12330958483394654802E-19,
        2.58338649229855792824E-18,
        -9.22757388433422397020E-18,
        -6.02245382101136893529E-18,
        1.27209366129625718019E-17,
        -7.38467944050343459915E-18,
        -1.12621351678044805188E-17,
        -7.99548733874154320698E-18,
        7.93799852980270009651E-18,
        1.13631059690613692916E-17,
        6.28574966921109182292E-18,
        -9.09127059732479750797E-18,
        -5.68483945981323604690E-18,
        -2.39433714951873391913E-18,
        1.32377987121086603149E-17,
        8.38447213301916195112E-18,
        -7.18073565643579775803E-18,
        2.41675163417429644481E-17,
        1.35209848201011995669E-19,
        7.83319637697443553176E-19,
        2.25027486307776334606E-17,
        -6.44886800345210524537E-18,
        2.05359532198581772306E-17,
        -7.76832079624544290855E-18,
        -1.51200433099673853612E-17,
        1.55787160771249324098E-18,
        -1.36507217930011090355E-17,
        -6.40796248302677739954E-19,
        -4.48876742994019837693E-18,
        -2.56335549994319655613E-17,
        -1.37467399349762015630E-17,
        -2.06967800279450089599E-17,
    ];
}
