using System;
using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using System.Reflection;

namespace Singulink.Numerics.Tests;

/// <summary>
/// Tests the decision of every operation that has to check the digit limit (646456974 digits, see <see cref="DigitLimitTests"/>) exactly at the limit: each
/// operation checks the digits it is about to materialize once, in a helper that returns what the operation needs (i.e. the alignment shift), so the helper
/// is called directly here with values just at and just beyond the limit. Nothing is materialized, so a decision that is wrong (or a check that is missing)
/// fails immediately instead of trying to compute an integer with hundreds of millions of digits.
/// </summary>
[PrefixTestClass]
public class DigitLimitSiteTests
{
    private const int Limit = 646456974;

    private const int TestTimeout = 10000;

    [TestMethod]
    public void Alignment()
    {
        // Addition and subtraction shift the mantissa of the value with the larger exponent: its digits plus the shift are the aligned digits.
        Assert.AreEqual(Limit - 1, Invoke<int>("GetAlignmentShift", new BigDecimal(1, Limit - 1), BigDecimal.One));
        Assert.AreEqual(Limit - 5, Invoke<int>("GetAlignmentShift", new BigDecimal(12345, Limit - 5), new BigDecimal(-7, 0)));
        Assert.AreEqual(Limit - 3, Invoke<int>("GetAlignmentShift", new BigDecimal(-123, -1000), new BigDecimal(9, -1000 - (Limit - 3))));
        Assert.AreEqual(0, Invoke<int>("GetAlignmentShift", new BigDecimal(5, int.MaxValue), new BigDecimal(3, int.MaxValue)));

        AssertTooManyDigits("GetAlignmentShift", new BigDecimal(1, Limit), BigDecimal.One);
        AssertTooManyDigits("GetAlignmentShift", new BigDecimal(12345, Limit - 4), new BigDecimal(-7, 0));
        AssertTooManyDigits("GetAlignmentShift", new BigDecimal(-123, -1000), new BigDecimal(9, -1000 - (Limit - 2)));
        AssertTooManyDigits("GetAlignmentShift", new BigDecimal(9, int.MaxValue), new BigDecimal(3, int.MinValue));
    }

    [TestMethod]
    public void Division()
    {
        // Divide shifts the dividend mantissa by max(maxExtendedPrecision, p, q) - p + q places, where p and q are the dividend and divisor digits.
        Assert.AreEqual(Limit - 1, Invoke<int>("GetDivisionScale", 1, 1, Limit - 1));
        Assert.AreEqual(Limit - 10, Invoke<int>("GetDivisionScale", 10, 3, Limit - 3));
        Assert.AreEqual(50, Invoke<int>("GetDivisionScale", 5, 5, 50));
        AssertTooManyDigits("GetDivisionScale", 1, 1, Limit);
        AssertTooManyDigits("GetDivisionScale", 10, 3, Limit - 2);
        AssertTooManyDigits("GetDivisionScale", 1, 1, int.MaxValue);

        // A divisor with more digits than the extended precision counts twice: the shift is 2 * q - p places.
        Assert.AreEqual(Limit - 1, Invoke<int>("GetDivisionScale", 1, Limit / 2, 1));
        AssertTooManyDigits("GetDivisionScale", 1, (Limit / 2) + 1, 1);
    }

    [TestMethod]
    public void ExactDivision()
    {
        // TryDivideExact shifts the dividend mantissa by ceil(10 * q / 3) + q places: with q = 3 * 49727459 that is 13 * 49727459 = limit - 7.
        Assert.AreEqual(Limit - 7, Invoke<int>("GetExactDivisionScale", 7, 3 * 49727459));
        AssertTooManyDigits("GetExactDivisionScale", 8, 3 * 49727459);

        // One more divisor digit adds ceil(10 / 3) + 1 = 5 places.
        Assert.AreEqual(Limit - 2, Invoke<int>("GetExactDivisionScale", 2, (3 * 49727459) + 1));
        AssertTooManyDigits("GetExactDivisionScale", 3, (3 * 49727459) + 1);
        AssertTooManyDigits("GetExactDivisionScale", int.MaxValue, int.MaxValue);
        Assert.AreEqual(13, Invoke<int>("GetExactDivisionScale", 50, 3));
    }

    [TestMethod]
    public void RoundedDivision()
    {
        // DivideRounded shifts the dividend mantissa by e1 - e2 + decimals places when that is not negative.
        Assert.AreEqual(Limit - 1, Invoke<int>("GetRoundedDivisionScale", 1, (long)Limit - 1));
        Assert.AreEqual(0, Invoke<int>("GetRoundedDivisionScale", Limit, 0L));
        AssertTooManyDigits("GetRoundedDivisionScale", 1, (long)Limit);
        AssertTooManyDigits("GetRoundedDivisionScale", Limit, 1L);
        AssertTooManyDigits("GetRoundedDivisionScale", 1, 4294967295L);
    }

    [TestMethod]
    public void IntegerConversion()
    {
        // Converting a value with a positive exponent to a BigInteger shifts the mantissa by the exponent.
        Assert.AreEqual(Limit - 1, Invoke<int>("GetIntegerConversionScale", new BigDecimal(1, Limit - 1)));
        Assert.AreEqual(Limit - 2, Invoke<int>("GetIntegerConversionScale", new BigDecimal(-12, Limit - 2)));
        AssertTooManyDigits("GetIntegerConversionScale", new BigDecimal(1, Limit));
        AssertTooManyDigits("GetIntegerConversionScale", new BigDecimal(-12, Limit - 1));
        AssertTooManyDigits("GetIntegerConversionScale", new BigDecimal(9, int.MaxValue));
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void PowerOfTen()
    {
        // 10^limit has one digit more than the limit. The smaller powers are not materialized here, so only the rejecting side is tested directly.
        foreach (long exponent in new[] { Limit, Limit + 1L, int.MaxValue, long.MaxValue / 2 })
        {
            var stopwatch = Stopwatch.StartNew();
            AssertTooManyDigits("GetPowerOfTen", exponent);
            Assert.IsTrue(stopwatch.ElapsedMilliseconds < 2000, $"10^{exponent} took {stopwatch.ElapsedMilliseconds} ms");
        }

        Assert.AreEqual(BigInteger.Pow(10, 1000), Invoke<BigInteger>("GetPowerOfTen", 1000L));
    }

    [TestMethod]
    [Timeout(TestTimeout, CooperativeCancellation = false)]
    public void OperationsThrowJustBeyondTheLimit()
    {
        // The operations reject the first value beyond the limit up front.
        var stopwatch = Stopwatch.StartNew();

        Assert.ThrowsExactly<OverflowException>(() => new BigDecimal(1, Limit) + 1);
        Assert.ThrowsExactly<OverflowException>(() => 1 - new BigDecimal(1, Limit));
        Assert.ThrowsExactly<OverflowException>(() => new BigDecimal(-12, Limit - 1) - new BigDecimal(1, -1));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Divide(1, 3, Limit));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideRounded(1, 7, Limit));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.DivideRounded(new BigDecimal(123, 1), 7, Limit - 3));
        Assert.ThrowsExactly<OverflowException>(() => (BigInteger)new BigDecimal(1, Limit));
        Assert.ThrowsExactly<OverflowException>(() => BigDecimal.Pow(3, 1354911292));

        Assert.IsTrue(stopwatch.ElapsedMilliseconds < 2000, $"took {stopwatch.ElapsedMilliseconds} ms");

        // Comparisons and the remainder never materialize the alignment.
        Assert.IsTrue(new BigDecimal(1, Limit) > 1);
        Assert.AreEqual(BigDecimal.One, new BigDecimal(1, Limit) % 3);
    }

    private static T Invoke<T>(string name, params object[] args)
    {
        try
        {
            return (T)GetMethod(name).Invoke(null, args)!;
        }
        catch (TargetInvocationException ex) when (ex.InnerException is not null)
        {
            throw ex.InnerException;
        }
    }

    private static void AssertTooManyDigits(string name, params object[] args)
    {
        string context = $"{name}({string.Join(", ", Array.ConvertAll(args, a => a is BigDecimal d ? d.ToString("R", CultureInfo.InvariantCulture) : a.ToString()))})";
        Assert.ThrowsExactly<OverflowException>(() => Invoke<object>(name, args), context);
    }

    private static MethodInfo GetMethod(string name)
    {
        return typeof(BigDecimal).GetMethod(name, BindingFlags.NonPublic | BindingFlags.Static) ?? throw new MissingMethodException(nameof(BigDecimal), name);
    }
}
