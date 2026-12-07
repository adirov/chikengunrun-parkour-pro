using ChickenGunRun.Audio;
using ChickenGunRun.Core;
using ChickenGunRun.Data;
using ChickenGunRun.Game;
using ChickenGunRun.Vision;

namespace ChickenGunRun;

static class Program
{
    [STAThread]
    static void Main()
    {
        ApplicationConfiguration.Initialize();

        var app = new App { Config = GameConfig.Load() };
        app.Levels = LevelSet.Load();
        app.Store = MySqlStore.Create(app.Config.MySqlConnectionString);

        using (var login = new LoginForm(app.Store))
        {
            if (login.ShowDialog() != DialogResult.OK) return;
            app.Player = login.Player;
        }

        app.Audio = new AudioManager(app.Config.SirenVolume, app.Config.MusicVolume);
        app.Classifier = new GestureClassifier();
        app.Classifier.Load();
        bool cameraOk = false;
        try
        {
            app.Camera = new CameraService(app.Config, app.Classifier);
            cameraOk = app.Camera.Start();
        }
        catch { /* нет камеры или OpenCV: играем с клавиатуры */ }
        app.Input = new GestureInput(app.Camera) { KeyboardMode = app.Config.StartInKeyboardMode || !cameraOk };

        using var form = new GameForm(app);
        Application.Run(form);
        app.Store.Save(app.Player);
        app.Dispose();
    }
}
