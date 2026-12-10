using ChickenGunRun.Data;

namespace ChickenGunRun;

/// <summary>Окно входа: имя и пароль. Нового игрока регистрирует автоматически.</summary>
public sealed class LoginForm : Form
{
    readonly IDataStore _store;
    readonly TextBox _name = new() { Left = 140, Top = 78, Width = 200, MaxLength = 32 };
    readonly TextBox _pass = new() { Left = 140, Top = 113, Width = 200, UseSystemPasswordChar = true };
    readonly Label _error = new() { Left = 20, Top = 185, Width = 330, Height = 36, ForeColor = Color.OrangeRed };

    public Player Player { get; private set; }

    public LoginForm(IDataStore store)
    {
        _store = store;
        Text = "Chikengunrun Parkour Pro";
        ClientSize = new Size(370, 250);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false; MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(28, 28, 44);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 10);

        Controls.Add(new Label { Text = "🐔 CHIKENGUNRUN", Left = 20, Top = 14, Width = 330, Height = 34, Font = new Font("Segoe UI", 17, FontStyle.Bold), ForeColor = Color.Gold });
        Controls.Add(new Label { Text = store.Status, Left = 20, Top = 48, Width = 330, Height = 20, Font = new Font("Segoe UI", 8), ForeColor = store.Online ? Color.LightGreen : Color.Orange });
        Controls.Add(new Label { Text = "Имя игрока:", Left = 20, Top = 81, Width = 110 });
        Controls.Add(new Label { Text = "Пароль:", Left = 20, Top = 116, Width = 110 });
        Controls.Add(_name); Controls.Add(_pass); Controls.Add(_error);
        var ok = new Button { Text = "ИГРАТЬ", Left = 140, Top = 148, Width = 200, Height = 32, BackColor = Color.Gold, ForeColor = Color.Black, FlatStyle = FlatStyle.Flat };
        ok.Click += (_, _) => TryLogin();
        Controls.Add(ok);
        AcceptButton = ok;
        _name.Text = Environment.UserName;
    }

    void TryLogin()
    {
        string name = _name.Text.Trim();
        if (name.Length < 2) { _error.Text = "Имя должно быть не короче 2 символов"; return; }
        try
        {
            var p = _store.Login(name, _pass.Text, out string error);
            if (p == null) { _error.Text = error; return; }
            if (TestAccount.Matches(name, _pass.Text) && p.MaxLevel < TestAccount.AllLevels)
            {
                // тестовый аккаунт: все уровни открыты (работает и с MySQL, и с файлом)
                p.MaxLevel = TestAccount.AllLevels;
                _store.Save(p);
            }
            Player = p;
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex) { _error.Text = "Ошибка базы: " + ex.Message; }
    }
}

/// <summary>Аккаунт для проверки и показа: логин user, пароль 123. Все уровни открыты.</summary>
public static class TestAccount
{
    public const string Name = "user", Password = "123";
    /// <summary>MaxLevel 11 = пройдены все 10 уровней: открыты уровни 1-10, спецуровни и бесконечный режим.</summary>
    public const int AllLevels = 11;
    public static bool Matches(string name, string password) =>
        name.Equals(Name, StringComparison.OrdinalIgnoreCase) && password == Password;
}
