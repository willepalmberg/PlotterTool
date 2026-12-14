using System.Windows;
using System.Windows.Input;

namespace PlotterTool
{
    public partial class MainWindow
    {
        // mm/min. Used for G0/G1/G2/G3 in the generated G-code and for the time estimate.
        float feedDraw = 1500;
        float feedTravel = 5000;

        const float MinFeed = 1f;
        const float MaxFeed = 100_000f;

        // Sets both speeds and updates the text boxes (used by New / Load)
        void SetSpeeds(float draw, float travel)
        {
            feedDraw = ValidFeed(draw, 1500);
            feedTravel = ValidFeed(travel, 5000);
            ShowSpeeds();
        }

        static float ValidFeed(float value, float fallback) =>
            float.IsFinite(value) && value >= MinFeed ? Math.Min(value, MaxFeed) : fallback;

        void ShowSpeeds()
        {
            DrawFeedText.Text = Fmt(feedDraw);
            TravelFeedText.Text = Fmt(feedTravel);
        }

        // LostFocus and Enter: take over valid input, revert invalid input
        void Speed_Changed(object sender, RoutedEventArgs e)
        {
            bool changed = false;

            if (TryParseFloat(DrawFeedText.Text, out float d) && d >= MinFeed && d <= MaxFeed && d != feedDraw)
            {
                feedDraw = d;
                changed = true;
            }
            if (TryParseFloat(TravelFeedText.Text, out float t) && t >= MinFeed && t <= MaxFeed && t != feedTravel)
            {
                feedTravel = t;
                changed = true;
            }

            ShowSpeeds();

            if (changed)
            {
                UpdateExportButton();   // the G-code is now out of date: generate again
                SetDirty(true);
            }
        }

        void SpeedField_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)
            {
                Speed_Changed(sender, e);
                ShapeObjectLayer.Focus();
                e.Handled = true;
            }
            else if (e.Key == Key.Escape)
            {
                ShowSpeeds();
                ShapeObjectLayer.Focus();
                e.Handled = true;
            }
        }
    }
}