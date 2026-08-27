namespace Weather;

public partial class App : Application
{
    public App()
    {
        InitializeComponent();
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(new MainPage())
        {
            Title = "Weather",
            Width = 520,
            Height = 900,
            MinimumWidth = 380,
            MinimumHeight = 560
        };
}
