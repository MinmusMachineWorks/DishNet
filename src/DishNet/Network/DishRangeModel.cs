using CommNet;

namespace DishNet.Network
{
    /// <summary>
    /// Stock's range model, replaced so stock code that still asks it doesn't contradict DishNet's
    /// links. Links come from <see cref="DishNetwork"/>, which doesn't use this. What does:
    /// <list type="bullet">
    /// <item><c>ModuleDataTransmitter.CanScienceTo</c> (science transmission) asks
    /// <see cref="InRange"/> about the first hop of the control path. That hop is already a
    /// DishNet link, so it's in range by definition: the answer is always yes.</item>
    /// <item>Part info in the editor shows stock's ranges against the DSN levels; those keep
    /// stock's square-root numbers, which DishNet's links ignore.</item>
    /// </list>
    /// </summary>
    public class DishRangeModel : IRangeModel
    {
        public double GetMaximumRange(double aPower, double bPower) => System.Math.Sqrt(aPower * bPower);

        public double GetNormalizedRange(double aPower, double bPower, double distance) => 1.0;

        public bool InRange(double aPower, double bPower, double sqrDistance) => true;
    }
}
