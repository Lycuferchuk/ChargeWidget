namespace ChargeWidget.Tests;

public class FullChargeTests
{
    /// One reading per word: a level, "+" while charging, "!" when it says that it has finished, "-" for no level, "gone" for no device.
    /// Gives the numbers of the readings that were reported as full.
    static int[] Reported(string readings)
    {
        var watch = new FullCharge();
        return readings.Split(' ').Select((word, i) => (Count: watch.Update(Read(word)).Count, i)).Where(x => x.Count > 0).Select(x => x.i).ToArray();
    }

    static List<Reading> Read(string word) => word == "gone" ? [] :
        [new("m", "Mouse", DeviceKind.Mouse, int.TryParse(word.TrimEnd('+', '!'), out int level) ? level : null, word.EndsWith('+'), Complete: word.EndsWith('!'))];

    [Theory]
    [InlineData("98+ 99+ 100+ 100+", 2)]  // once
    [InlineData("99+ 100", 1)]            // no longer charging because it is full
    [InlineData("97 100+", 1)]            // plugged in between two readings
    [InlineData("99+ - 100+", 2)]         // slept in between
    [InlineData("99+ 100+ 99+ 100+ 98 100+", 1)] // topped up on the cable
    [InlineData("99+ 100+ 95 100+", 1, 3)]       // used and charged again
    [InlineData("99+ 100+ gone 99+ 100+", 1, 4)] // plugged in again under the id it has on a cable
    [InlineData("50 -+ 100!", 2)]         // no level while charging
    [InlineData("-+ 100!", 1)]            // the same, charging from the start
    [InlineData("50+ 99+ 100! 99+ 100!", 2)] // topped up on the cable, rough levels
    [InlineData("50 -+ 100! -+ 100!", 2)]    // the same without a level
    public void Reports_a_device_that_becomes_full(string readings, params int[] expected) => Assert.Equal(expected, Reported(readings));

    [Theory]
    [InlineData("100+ 100+")]     // already full at the start
    [InlineData("100 100+")]      // plugged in while full
    [InlineData("99 100")]        // never charging
    [InlineData("60+ 61 100")]    // unplugged before it was full
    [InlineData("-+ -+ 100")]     // no level on a cable
    [InlineData("99+ gone 100+")] // a new connection
    [InlineData("100! 100!")]     // finished before the start
    [InlineData("50 -+ 100")]     // unplugged when full, without a word that it has finished
    public void Stays_silent_otherwise(string readings) => Assert.Empty(Reported(readings));

    [Fact]
    public void Follows_each_device_on_its_own()
    {
        static Reading Device(string key, int level) => new(key, key, DeviceKind.Mouse, level, true);
        var watch = new FullCharge();
        watch.Update([Device("a", 99), Device("b", 50)]);
        Assert.Equal("a", Assert.Single(watch.Update([Device("a", 100), Device("b", 51)])).Key);
        Assert.Equal("b", Assert.Single(watch.Update([Device("a", 100), Device("b", 100)])).Key);
    }
}
