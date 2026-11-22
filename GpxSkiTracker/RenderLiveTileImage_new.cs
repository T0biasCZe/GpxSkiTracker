// NEW RenderLiveTileImage method - replace the old one in MainViewModel.cs
private void RenderLiveTileImage(string kmText, string timeText, int upCount, int downCount, int sampleCount, string recordingDurationText)
{
    try
    {
        const int tileWidth = 336;
        const int tileHeight = 336;

        // Build bottom line
        string bottomLine;
        if ((upCount + downCount) > 0)
        {
            bottomLine = string.Format(CultureInfo.InvariantCulture, "{0}↑ {1}↓", upCount, downCount);
        }
        else
        {
            bottomLine = recordingDurationText;
        }

        // Create Grid with accent color and text at fixed positions
        var tileGrid = new Grid
        {
            Width = tileWidth,
            Height = tileHeight,
            Background = new SolidColorBrush(new Color { A = 255, R = 0x1F, G = 0x76, B = 0xD2 }) // WP accent blue
        };

        // KM - top-left at (20, 20), 84pt bold
        var tbKm = new TextBlock
        {
            Text = kmText,
            FontSize = 84,
            FontWeight = FontWeights.Bold,
            Foreground = new SolidColorBrush(Colors.White),
            TextAlignment = TextAlignment.Left
        };
        Canvas.SetLeft(tbKm, 20);
        Canvas.SetTop(tbKm, 20);
        tileGrid.Children.Add(tbKm);

        // TIME - left side at (20, 120), 48pt
        var tbTime = new TextBlock
        {
            Text = timeText,
            FontSize = 48,
            FontWeight = FontWeights.Normal,
            Foreground = new SolidColorBrush(Colors.White),
            TextAlignment = TextAlignment.Left
        };
        Canvas.SetLeft(tbTime, 20);
        Canvas.SetTop(tbTime, 120);
        tileGrid.Children.Add(tbTime);

        // UP/DOWN or DURATION - left side at (20, 185), 32pt
        var tbBottom = new TextBlock
        {
            Text = bottomLine,
            FontSize = 32,
            FontWeight = FontWeights.Normal,
            Foreground = new SolidColorBrush(Colors.White),
            TextAlignment = TextAlignment.Left
        };
        Canvas.SetLeft(tbBottom, 20);
        Canvas.SetTop(tbBottom, 185);
        tileGrid.Children.Add(tbBottom);

        // Measure and arrange
        tileGrid.Measure(new Size(tileWidth, tileHeight));
        tileGrid.Arrange(new Rect(0, 0, tileWidth, tileHeight));

        // Render to WriteableBitmap
        var wb = new WriteableBitmap(tileWidth, tileHeight);
        wb.Render(tileGrid, null);
        wb.Invalidate();

        // Save to isolated storage with cache-busting
        using (var iso = IsolatedStorageFile.GetUserStoreForApplication())
        {
            if (!iso.DirectoryExists("Shared")) iso.CreateDirectory("Shared");
            if (!iso.DirectoryExists("Shared/ShellContent")) iso.CreateDirectory("Shared/ShellContent");

            string timestamp = DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture);
            string path = "Shared/ShellContent/LiveTile_" + timestamp + ".png";

            // Delete old tiles
            try
            {
                var oldFiles = iso.GetFileNames("Shared/ShellContent/LiveTile_*.png");
                foreach (var oldFile in oldFiles)
                {
                    iso.DeleteFile("Shared/ShellContent/" + oldFile);
                }
            }
            catch { }

            // Save new tile
            using (var stream = iso.CreateFile(path))
            {
                wb.SaveJpeg(stream, tileWidth, tileHeight, 0, 100);
            }

            // Update primary tile
            var primary = ShellTile.ActiveTiles.FirstOrDefault();
            if (primary != null)
            {
                var data = new StandardTileData
                {
                    BackgroundImage = new Uri("isostore:/Shared/ShellContent/LiveTile_" + timestamp + ".png", UriKind.Absolute),
                    Count = 0
                };
                try { primary.Update(data); } catch { }
            }
        }
    }
    catch (Exception ex)
    {
        Debug.WriteLine("RenderLiveTileImage error: " + ex.Message);
    }
}
