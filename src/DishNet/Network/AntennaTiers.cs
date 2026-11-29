namespace DishNet.Network
{
    /// <summary>A DishNet antenna's numbers: an omni range, or a dish range and cone, and its power draw.</summary>
    public struct TierAntenna
    {
        public double Omni;
        public double Dish;
        /// <summary>The full cone, in degrees.</summary>
        public double Angle;
        public double EnergyCost;

        public string Summary => Dish > 0.0
            ? $"dish {Dish:0.###E+0} m, {Angle:0.###}° cone, {EnergyCost:0.##} EC/s"
            : $"omni {Omni:0.###E+0} m, {EnergyCost:0.##} EC/s";
    }

    /// <summary>
    /// RemoteTech's range tiers, applied to a stock antenna's type and power (docs/DESIGN.md §6,
    /// step 3). Used for auto antennas and for the dish a Breaking Ground antenna gives its central
    /// station.
    /// </summary>
    public static class AntennaTiers
    {
        public static TierAntenna For(AntennaType type, double power)
        {
            bool relay = type == AntennaType.RELAY;
            if (power <= 1e6) return new TierAntenna { Omni = 5.0 * power, EnergyCost = 0.13 };
            if (power <= 1e8) return Dish(20e6, 90.0, 0.55);
            if (power <= 5e9) return relay ? Dish(200e6, 12.5, 1.15) : Dish(50e6, 45.0, 0.8);
            if (power <= 5e10) return Dish(25e9, 0.12, 1.0);
            return relay ? Dish(250e9, 0.025, 1.1) : Dish(40e9, 0.06, 0.95);
        }

        private static TierAntenna Dish(double range, double angle, double energy) =>
            new TierAntenna { Dish = range, Angle = angle, EnergyCost = energy };
    }
}
