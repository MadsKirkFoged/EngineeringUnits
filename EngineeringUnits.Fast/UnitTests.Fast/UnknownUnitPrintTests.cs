using EngineeringUnits.Fast;
using System.Globalization;
using EU = global::EngineeringUnits;

namespace UnitTests.Fast;

/// <summary>
/// unknown.ToString() prints its unit, although an UnknownUnit is only a double at runtime: the analyzer knows the unit at
/// compile time and its generator redirects each call (C# interceptors) to print it. This project is built with that
/// generator, like any project that uses EngineeringUnits.Fast, so these tests run the real thing.
/// </summary>
[TestClass]
public class UnknownUnitPrintTests
{
    private static readonly MassFlow massFlow = MassFlow.FromKilogramPerSecond(2);
    private static readonly Enthalpy enthalpy = Enthalpy.FromJoulePerKilogram(3);
    private static readonly Length length = Length.FromMeter(2);
    private static readonly Duration time = Duration.FromSecond(4);
    private static readonly Mass mass = Mass.FromKilogram(3);
    private static readonly Power power = Power.FromWatt(3);
    private static readonly Force force = Force.FromNewton(2);
    private static readonly Temperature temperature = Temperature.FromKelvin(5);
    private static readonly ElectricCurrent current = ElectricCurrent.FromAmpere(3);
    private static readonly AmountOfSubstance amount = AmountOfSubstance.FromMole(2);
    private static readonly Cost cost = Cost.FromUSDollar(8);

    private static readonly EU.MassFlow cMassFlow = EU.MassFlow.FromKilogramPerSecond(2);
    private static readonly EU.Enthalpy cEnthalpy = EU.Enthalpy.FromJoulePerKilogram(3);
    private static readonly EU.Length cLength = EU.Length.FromMeter(2);
    private static readonly EU.Duration cTime = EU.Duration.FromSecond(4);
    private static readonly EU.Mass cMass = EU.Mass.FromKilogram(3);
    private static readonly EU.Power cPower = EU.Power.FromWatt(3);
    private static readonly EU.Force cForce = EU.Force.FromNewton(2);
    private static readonly EU.Temperature cTemperature = EU.Temperature.FromKelvin(5);
    private static readonly EU.ElectricCurrent cCurrent = EU.ElectricCurrent.FromAmpere(3);
    private static readonly EU.AmountOfSubstance cAmount = EU.AmountOfSubstance.FromMole(2);
    private static readonly EU.Cost cCost = EU.Cost.FromUSDollar(8);

    [TestMethod]
    public void ToString_PrintsTheUnit()
    {
        Assert.AreEqual("6 W", (massFlow * enthalpy).ToString());

        var heat = massFlow * enthalpy;
        Assert.AreEqual("6 W", heat.ToString());
        Assert.AreEqual("6.00 W", heat.ToString("F2"));
        Assert.AreEqual("6", heat.ToString("V4"));
        Assert.AreEqual("W", heat.ToString("A"));
        Assert.AreEqual("6 W", heat.ToString(CultureInfo.InvariantCulture));
        Assert.AreEqual("6,00 W", heat.ToString("F2", CultureInfo.GetCultureInfo("da-DK")));
    }

    [TestMethod]
    public void ToString_SameTextAsTheNamedQuantity()
    {
        var heat = massFlow * enthalpy;
        Power named = heat;

        Assert.AreEqual(named.ToString(), heat.ToString());
        Assert.AreEqual(named.ToString("S2"), heat.ToString("S2"));
        Assert.AreEqual(named.ToString("F3", CultureInfo.GetCultureInfo("da-DK")), heat.ToString("F3", CultureInfo.GetCultureInfo("da-DK")));
    }

    [TestMethod]
    public void Nullable_PrintsTheUnit_AndNothingForNull()
    {
        UnknownUnit? heat = Flag(true) ? massFlow * enthalpy : null;
        UnknownUnit? none = Flag(false) ? massFlow * enthalpy : null;

        Assert.AreEqual("6 W", heat.ToString());
        Assert.AreEqual("6.0 W", heat.ToString("F1"));
        Assert.AreEqual("6 W", heat.ToString(CultureInfo.InvariantCulture));
        Assert.AreEqual("6,0 W", heat.ToString("F1", CultureInfo.GetCultureInfo("da-DK")));
        Assert.AreEqual("6 W", heat?.ToString());
        Assert.AreEqual("6.0 W", heat?.ToString("F1"));

        // "" like Nullable<T>.ToString(), and null from ?.
        Assert.AreEqual("", none.ToString());
        Assert.AreEqual("", none.ToString("F1"));
        Assert.AreEqual("", none.ToString(CultureInfo.InvariantCulture));
        Assert.AreEqual("", none.ToString("F1", CultureInfo.InvariantCulture));
        Assert.IsNull(none?.ToString());

        static bool Flag(bool value) => value;
    }

    [TestMethod]
    public void NamedDimensions_PrintLikeTheOriginal()
    {
        Same((cMassFlow * cEnthalpy)!.ToString(), (massFlow * enthalpy).ToString());            // W
        Same((cLength * cLength)!.ToString(), (length * length).ToString());                    // m²
        Same((cLength / cTime)!.ToString(), (length / time).ToString());                        // m/s
        Same((cForce * cLength)!.ToString(), (force * length).ToString());                      // J - Energy before Torque, like the original
        Same((cPower * cTime)!.ToString(), (power * time).ToString());                          // J
        Same((cPower / (cLength * cLength))!.ToString(), (power / (length * length)).ToString()); // W/m²
        Same((cMass / (cLength * cLength * cLength))!.ToString(), (mass / (length * length * length)).ToString()); // kg/m³
        Same((cForce / (cLength * cLength))!.ToString(), (force / (length * length)).ToString()); // Pa
        Same((1 / cTime)!.ToString(), (1 / time).ToString());                                   // Hz
        Same((cLength / cLength)!.ToString(), (length / length).ToString());                    // a plain number
        Same((cPower * cTime / cTemperature)!.ToString(), (power * time / temperature).ToString()); // J/K
        Same((cPower / cCurrent)!.ToString(), (power / current).ToString());                    // V
        Same((cCurrent * cTime)!.ToString(), (current * time).ToString());                      // C
        Same((cCost / cMass)!.ToString(), (cost / mass).ToString());                            // $/kg
        Same((cAmount / cTime)!.ToString(), (amount / time).ToString());                        // mol/s
        Same((cTemperature / cLength)!.ToString(), (temperature / length).ToString());          // K/m
    }

    // No named quantity has these dimensions: the SI base units, written like the original writes them
    [TestMethod]
    public void OtherDimensions_PrintSIBaseUnitsLikeTheOriginal()
    {
        Assert.AreEqual("6 (m⁵·kg)/s³", (power * length * length * length / 4).ToString());

        Same((cPower * cLength * cLength * cLength)!.ToString(), (power * length * length * length).ToString());   // (m⁵·kg)/s³
        Same((cLength * cLength * cLength * cLength * cLength)!.ToString(), (length * length * length * length * length).ToString()); // m⁵
        Same((cMass * cMass)!.ToString(), (mass * mass).ToString());                                                  // kg²
        Same((cMass * cLength / cTime)!.ToString(), (mass * length / time).ToString());                              // (m·kg)/s
        Same((cMass * cTemperature / (cLength * cTime))!.ToString(), (mass * temperature / (length * time)).ToString()); // two above, two below
        Same((cMass * cLength * cTemperature / cTime)!.ToString(), (mass * length * temperature / time).ToString()); // three above: a product
        Same((1 / (cLength * cLength * cTime))!.ToString(), (1 / (length * length * time)).ToString());              // nothing above: a product
        Same((cCurrent * cCurrent * cTime)!.ToString(), (current * current * time).ToString());                      // s·A²
        Same((cCost * cMass)!.ToString(), (cost * mass).ToString());                                                  // kg·$
        Same((cAmount * cLength)!.ToString(), (amount * length).ToString());                                          // m·mol
        Same((cMass / (cTime * cTime * cTime * cAmount))!.ToString(), (mass / (time * time * time * amount)).ToString());
        Same((cTemperature * cTemperature / cMass)!.ToString(), (temperature * temperature / mass).ToString());
    }

    [TestMethod]
    public void TaggedValues_PrintTheirUnit()
    {
        // A [UnitDimension] constant: m³/(kg·s²), no named quantity
        Assert.AreEqual("m³/(s²·kg)", Constants.GravitationalConstant.ToString("A"));
        Assert.AreEqual("W", Tagged.Heat.ToString("A"));
        Assert.AreEqual("6 W", Tagged.Give(massFlow, enthalpy).ToString());
    }

    [TestMethod]
    public void MathHelpers_KeepTheUnit()
    {
        Assert.AreEqual("2 m", (length * length).Sqrt().ToString());
        Assert.AreEqual("8 m³", ((UnknownUnit)length).Pow(3).ToString());
        Assert.AreEqual("6 W", (massFlow * -enthalpy).Abs().ToString());
    }

    // Not a call on the value, so nothing can be redirected: the analyzer reports these (EUF0010) and they print [?]
    [TestMethod]
    public void NotACallOnTheValue_StillPrintsQuestionMark()
    {
        var heat = massFlow * enthalpy;

#pragma warning disable EUF0010
        Assert.AreEqual("6 [?]", $"{heat}");
        Assert.AreEqual("Q = 6 [?]", "Q = " + heat);
        Assert.AreEqual("6 [?]", string.Format("{0}", heat));
#pragma warning restore EUF0010

        // ... and with the fix the analyzer offers
        Assert.AreEqual("6 W", $"{heat.ToString()}");
        Assert.AreEqual("6.0 W", $"{heat.ToString("F1")}");
        Assert.AreEqual("Q = 6 W", "Q = " + heat.ToString());
        Assert.AreEqual("6 W", string.Format("{0}", heat.ToString()));
    }

    // A unit the analyzer can't follow is not guessed
    [TestMethod]
    public void UnprovenUnit_PrintsQuestionMark()
    {
#pragma warning disable EUF0010
        Assert.AreEqual("6 [?]", Untagged(massFlow * enthalpy));
#pragma warning restore EUF0010
    }

#pragma warning disable EUF0007, EUF0010
    private static string Untagged(UnknownUnit value) => value.ToString();
#pragma warning restore EUF0007, EUF0010

    private static void Same(string original, string fast) => Assert.AreEqual(original, fast);

    private static class Tagged
    {
        [UnitDimension(BaseunitType.mass, 1, BaseunitType.length, 2, BaseunitType.time, -3)]
        public static readonly UnknownUnit Heat = Power.FromWatt(6);

        [return: UnitDimension(BaseunitType.mass, 1, BaseunitType.length, 2, BaseunitType.time, -3)]
        public static UnknownUnit Give(MassFlow m, Enthalpy h) => m * h;
    }
}
