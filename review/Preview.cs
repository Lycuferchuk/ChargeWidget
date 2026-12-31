namespace ChargeWidget;

/// Review only: replaces App/Preview.cs and saves the strip in every plate state.
static class Preview
{
    public static void Render(string folder)
    {
        Shown[] devices = [
            new(new("a", "Mouse", DeviceKind.Mouse, 93, false), DateTime.Now, false),
            new(new("b", "Keyboard", DeviceKind.Keyboard, 67, false), DateTime.Now, true)];
        foreach (bool light in new[] { false, true })
            foreach (int percent in new[] { 100, 150 })
                foreach (var state in new[] { "normal", "hover", "pressed" })
                {
                    using var strip = StripArt.Paint(devices, percent / 100f, new Theme(light), state != "normal", state == "pressed");
                    strip.Save(Path.Combine(folder, $"{(light ? "light" : "dark")}-{percent}-{state}.png"));
                }
    }
}
