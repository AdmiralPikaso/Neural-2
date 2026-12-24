namespace Neural2;

internal sealed class RecognitionForm : Form
{
    private readonly PictureBox preview = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.FromArgb(238, 241, 245) };
    private readonly PictureBox normalized = new() { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.Zoom,
        BackColor = Color.White };
    private readonly ComboBox letter = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 125 };
    private readonly ComboBox split = new() { DropDownStyle = ComboBoxStyle.DropDownList, Width = 125 };
    private readonly Button cameraButton = new() { Text = "Включить камеру", AutoSize = true };
    private readonly Button photoButton = new() { Text = "Открыть фото", AutoSize = true };
    private readonly Button saveButton = new() { Text = "Сохранить пример", AutoSize = true };
    private readonly Button trainButton = new() { Text = "Обучить", AutoSize = true };
    private readonly Button folderButton = new() { Text = "Папка выборок", AutoSize = true };
    private readonly TextBox details = new() { Dock = DockStyle.Fill, ReadOnly = true, Multiline = true,
        ScrollBars = ScrollBars.Both, WordWrap = false, BackColor = Color.White,
        Font = new Font("Consolas", 10) };
    private readonly Label status = new() { Dock = DockStyle.Fill, AutoEllipsis = true, TextAlign = ContentAlignment.MiddleLeft };
    private readonly System.Windows.Forms.Timer frames = new() { Interval = 100 };
    private WebCamera? camera;
    private StudentNetwork? network;
    private LibraryNetwork? library;
    private string dataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Neural-2");
    private string ModelPath => Path.Combine(dataFolder, "model.bin");
    private string LibraryPath => Path.Combine(dataFolder, "library.bin");
    private bool training;

    public RecognitionForm()
    {
        Text = "Распознавание греческих букв";
        ClientSize = new Size(960, 620);
        MinimumSize = new Size(860, 510);
        Font = new Font("Segoe UI", 10);
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12), RowCount = 4,
            ColumnCount = 3 };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 58));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 16));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 26));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        Controls.Add(layout);

        var top = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        top.Controls.AddRange([cameraButton, photoButton,
            MakeButton("Распознать", Recognize), trainButton, folderButton]);
        layout.Controls.Add(top, 0, 0);
        layout.SetColumnSpan(top, 3);

        letter.Items.AddRange(GreekAlphabet.Symbols.Select((symbol, i) => $"{symbol} — {GreekAlphabet.Names[i]}")
            .ToArray());
        letter.SelectedIndex = 0;
        split.Items.AddRange(["Обучение", "Проверка"]);
        split.SelectedIndex = 0;
        var recording = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = false };
        recording.Controls.AddRange([letter, split, saveButton]);
        layout.Controls.Add(recording, 0, 1);
        layout.SetColumnSpan(recording, 3);

        layout.Controls.Add(Panel("Кадр или фото", preview), 0, 2);
        layout.Controls.Add(Panel("Образ 32 × 32", normalized), 1, 2);
        layout.Controls.Add(Panel("Результаты", details), 2, 2);
        layout.Controls.Add(status, 0, 3);
        layout.SetColumnSpan(status, 3);

        cameraButton.Click += async (_, _) => await ToggleCameraAsync();
        photoButton.Click += (_, _) => OpenPhoto();
        trainButton.Click += async (_, _) => await TrainAsync();
        saveButton.Click += (_, _) => SaveExample();
        folderButton.Click += (_, _) => ChooseFolder();
        frames.Tick += (_, _) => UpdateFrame();
        preview.Paint += (_, e) => DrawGuide(e.Graphics);
        LoadModel();
    }

    private static GroupBox Panel(string title, Control content)
    {
        var box = new GroupBox { Text = title, Dock = DockStyle.Fill };
        box.Controls.Add(content);
        return box;
    }

    private static Button MakeButton(string text, Action action)
    {
        var button = new Button { Text = text, AutoSize = true };
        button.Click += (_, _) => action();
        return button;
    }

    private async Task ToggleCameraAsync()
    {
        if (camera is not null)
        {
            StopCamera();
            SetImage(preview, null);
            status.Text = "Камера выключена.";
            return;
        }

        cameraButton.Enabled = photoButton.Enabled = false;
        WebCamera? starting = null;
        try
        {
            starting = new WebCamera();
            await starting.StartAsync();
            if (IsDisposed)
            {
                starting.Dispose();
                return;
            }
            camera = starting;
            SetImage(preview, null);
            SetImage(normalized, null);
            cameraButton.Text = "Выключить камеру";
            status.Text = "Поместите одну букву в рамку. Белый лист должен закрывать всю рамку.";
            frames.Start();
        }
        catch (Exception exception)
        {
            starting?.Dispose();
            if (!IsDisposed)
                status.Text = $"Камера недоступна. {exception.Message}";
        }
        finally
        {
            if (!IsDisposed)
                cameraButton.Enabled = photoButton.Enabled = true;
        }
    }

    private void StopCamera()
    {
        frames.Stop();
        camera?.Dispose();
        camera = null;
        cameraButton.Text = "Включить камеру";
    }

    private void UpdateFrame()
    {
        try
        {
            if (camera?.TryGetFrame() is Bitmap image)
                SetImage(preview, image);
        }
        catch (Exception exception)
        {
            StopCamera();
            SetImage(preview, null);
            status.Text = $"Ошибка захвата кадра. {exception.Message}";
        }
    }

    private static Rectangle Guide(Image image)
    {
        int side = Math.Max(1, (int)(Math.Min(image.Width, image.Height) * 0.72));
        return new Rectangle((image.Width - side) / 2, (image.Height - side) / 2, side, side);
    }

    private void DrawGuide(Graphics graphics)
    {
        if (camera is null || preview.Image is not Image image)
            return;
        double scale = Math.Min((double)preview.Width / image.Width, (double)preview.Height / image.Height);
        Rectangle guide = Guide(image);
        float x = (preview.Width - (float)(image.Width * scale)) / 2 + (float)(guide.X * scale);
        float y = (preview.Height - (float)(image.Height * scale)) / 2 + (float)(guide.Y * scale);
        using var pen = new Pen(Color.DeepSkyBlue, 2);
        graphics.DrawRectangle(pen, x, y, (float)(guide.Width * scale), (float)(guide.Height * scale));
    }

    private void OpenPhoto()
    {
        using var dialog = new OpenFileDialog { Filter = "Изображения (*.png;*.jpg;*.jpeg;*.bmp)|*.png;*.jpg;*.jpeg;*.bmp" };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        try
        {
            using var stream = File.OpenRead(dialog.FileName);
            using var image = Image.FromStream(stream);
            var copy = new Bitmap(image);
            StopCamera();
            SetImage(preview, copy);
            SetImage(normalized, null);
            status.Text = $"Открыто фото {Path.GetFileName(dialog.FileName)}";
        }
        catch (Exception exception)
        {
            status.Text = $"Ошибка открытия фото. {exception.Message}";
        }
    }

    private Bitmap? Snapshot()
    {
        if (preview.Image is not Bitmap image)
            return null;
        return camera is null ? new Bitmap(image) : image.Clone(Guide(image), image.PixelFormat);
    }

    private Glyph? PreviewGlyph(Bitmap? image)
    {
        Glyph? glyph = image is null ? null : Glyph.FromImage(image);
        SetImage(normalized, glyph?.ToBitmap());
        if (glyph is null)
            status.Text = image is null ? "Включите камеру или откройте фото." : "Не удалось выделить букву.";
        return glyph;
    }

    private void Recognize()
    {
        try
        {
            using Bitmap? image = Snapshot();
            Glyph? glyph = PreviewGlyph(image);
            if (glyph is null)
                return;
            if (network is null || library is null)
            {
                details.Text = "Сети ещё не обучены.\r\n\r\n"
                    + "1. Для каждой из 10 букв выберите её в списке, режим «Обучение» и нажмите «Сохранить пример» "
                    + "(нужно хотя бы по одному примеру, лучше 10–20).\r\n"
                    + "2. Нажмите кнопку «Обучить» и дождитесь надписи «Обучение завершено. Модель сохранена.»\r\n"
                    + "3. Затем снова нажмите «Распознать».";
                status.Text = "Сначала соберите примеры всех 10 букв и нажмите «Обучить».";
                return;
            }
            double[] features = glyph.GetFeatures();
            double[] studentScores = network.Predict(features);
            double[] libraryScores = library.Predict(features);
            int studentBest = Array.IndexOf(studentScores, studentScores.Max());
            int libraryBest = Array.IndexOf(libraryScores, libraryScores.Max());
            var lines = new List<string>
            {
                $"Самописная:    {GreekAlphabet.Symbols[studentBest]} — {GreekAlphabet.Names[studentBest]}, {studentScores[studentBest]:P1}",
                $"Библиотечная:  {GreekAlphabet.Symbols[libraryBest]} — {GreekAlphabet.Names[libraryBest]}, {libraryScores[libraryBest]:P1}",
                "",
                "Буква  самописн.  Accord"
            };
            for (int i = 0; i < GreekAlphabet.Symbols.Count; i++)
                lines.Add($"{GreekAlphabet.Symbols[i]}      {studentScores[i],7:P1}  {libraryScores[i],6:P1}");
            details.Text = string.Join("\r\n", lines);
            status.Text = "Кадр распознан обеими сетями.";
        }
        catch (Exception exception)
        {
            status.Text = $"Ошибка распознавания. {exception.Message}";
        }
    }

    private void SaveExample()
    {
        try
        {
            using Bitmap? image = Snapshot();
            if (PreviewGlyph(image) is null || image is null)
                return;
            Dataset.SaveImage(dataFolder, split.SelectedIndex == 1, letter.SelectedIndex, image);
            status.Text = $"Сохранено в выборку «{split.Text}» — {letter.Text}";
        }
        catch (Exception exception)
        {
            status.Text = $"Ошибка сохранения. {exception.Message}";
        }
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog
        {
            Description = "Папка с train, test и моделью",
            SelectedPath = dataFolder,
            UseDescriptionForTitle = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        dataFolder = dialog.SelectedPath;
        LoadModel();
    }

    private void LoadModel()
    {
        network = null;
        library = null;
        details.Clear();
        string? problem = null;
        try
        {
            if (File.Exists(ModelPath))
                network = StudentNetwork.Load(ModelPath);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            problem = $"самописная модель — {exception.Message}";
        }
        try
        {
            if (File.Exists(LibraryPath))
                library = LibraryNetwork.Load(LibraryPath);
        }
        catch (Exception exception) when (exception is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            problem ??= $"библиотечная модель — {exception.Message}";
        }
        if (problem is not null)
            status.Text = $"Не удалось загрузить модель. {problem}";
        else if (network is not null && library is not null)
            status.Text = $"Модели загружены · {dataFolder}";
        else if (network is not null || library is not null)
            status.Text = $"Загружена только одна модель — обучите сети заново. · {dataFolder}";
        else
            status.Text = $"Папка выборок · {dataFolder}";
    }

    private async Task TrainAsync()
    {
        training = true;
        trainButton.Enabled = saveButton.Enabled = folderButton.Enabled = false;
        status.Text = "Идёт обучение…";
        details.Clear();
        try
        {
            var result = await Task.Run(() => Training.Run(dataFolder, ModelPath, LibraryPath));
            network = result.Student;
            library = result.Library;
            details.Text = result.Report;
            status.Text = "Обучение завершено. Модель сохранена.";
        }
        catch (Exception exception)
        {
            status.Text = "Обучение не завершилось.";
            details.Text = exception.Message;
        }
        finally
        {
            training = false;
            trainButton.Enabled = saveButton.Enabled = folderButton.Enabled = true;
        }
    }

    private static void SetImage(PictureBox target, Image? image)
    {
        Image? old = target.Image;
        target.Image = image;
        old?.Dispose();
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (training && e.CloseReason == CloseReason.UserClosing)
        {
            e.Cancel = true;
            status.Text = "Дождитесь сохранения модели.";
        }
    }

    protected override void OnFormClosed(FormClosedEventArgs e)
    {
        StopCamera();
        frames.Dispose();
        SetImage(preview, null);
        SetImage(normalized, null);
        base.OnFormClosed(e);
    }
}
