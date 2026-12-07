-- Chikengunrun Parkour Pro: схема базы данных MySQL
-- Запуск:  mysql -u root -p < database/schema.sql

CREATE DATABASE IF NOT EXISTS chickengunrun CHARACTER SET utf8mb4 COLLATE utf8mb4_unicode_ci;
USE chickengunrun;

-- Игроки
CREATE TABLE IF NOT EXISTS players (
    id            INT AUTO_INCREMENT PRIMARY KEY,
    name          VARCHAR(32)  NOT NULL UNIQUE,
    password_hash CHAR(64)     NOT NULL,
    created_at    DATETIME     NOT NULL DEFAULT CURRENT_TIMESTAMP
);

-- Прогресс: открытые уровни, монеты, выбранные скины
CREATE TABLE IF NOT EXISTS progress (
    player_id     INT PRIMARY KEY,
    max_level     INT NOT NULL DEFAULT 1,      -- 11 = открыт бесконечный режим
    coins         INT NOT NULL DEFAULT 0,
    chicken_skin  VARCHAR(32) NOT NULL DEFAULT 'chicken_classic',
    bazooka_skin  VARCHAR(32) NOT NULL DEFAULT 'bazooka_classic',
    FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE
);

-- Рекорды: каждая завершённая попытка (level 0 = бесконечный режим)
CREATE TABLE IF NOT EXISTS records (
    id         INT AUTO_INCREMENT PRIMARY KEY,
    player_id  INT NOT NULL,
    level      INT NOT NULL,
    score      INT NOT NULL,
    max_combo  INT NOT NULL,
    accuracy   DECIMAL(5,2) NOT NULL,
    played_at  DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE,
    INDEX idx_records_level_score (level, score DESC)
);

-- Общая статистика игрока
CREATE TABLE IF NOT EXISTS player_stats (
    player_id         INT PRIMARY KEY,
    deaths            INT NOT NULL DEFAULT 0,
    foxes_killed      INT NOT NULL DEFAULT 0,
    eagles_killed     INT NOT NULL DEFAULT 0,
    aliens_killed     INT NOT NULL DEFAULT 0,
    asteroids_smashed INT NOT NULL DEFAULT 0,
    bosses_killed     INT NOT NULL DEFAULT 0,
    total_score       BIGINT NOT NULL DEFAULT 0,
    play_time_sec     INT NOT NULL DEFAULT 0,
    best_combo        INT NOT NULL DEFAULT 0,
    FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE
);

-- Точность по каждому жесту
CREATE TABLE IF NOT EXISTS gesture_stats (
    player_id  INT NOT NULL,
    gesture    VARCHAR(16) NOT NULL,
    attempts   INT NOT NULL DEFAULT 0,
    hits       INT NOT NULL DEFAULT 0,
    perfects   INT NOT NULL DEFAULT 0,
    PRIMARY KEY (player_id, gesture),
    FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE
);

-- Справочник достижений
CREATE TABLE IF NOT EXISTS achievements (
    code        VARCHAR(32) PRIMARY KEY,
    title       VARCHAR(64) NOT NULL,
    description VARCHAR(200) NOT NULL
);

CREATE TABLE IF NOT EXISTS player_achievements (
    player_id    INT NOT NULL,
    code         VARCHAR(32) NOT NULL,
    unlocked_at  DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (player_id, code),
    FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE,
    FOREIGN KEY (code) REFERENCES achievements(code)
);

-- Справочник скинов
CREATE TABLE IF NOT EXISTS skins (
    code   VARCHAR(32) PRIMARY KEY,
    kind   ENUM('chicken','bazooka') NOT NULL,
    title  VARCHAR(64) NOT NULL,
    price  INT NOT NULL
);

CREATE TABLE IF NOT EXISTS player_skins (
    player_id INT NOT NULL,
    code      VARCHAR(32) NOT NULL,
    PRIMARY KEY (player_id, code),
    FOREIGN KEY (player_id) REFERENCES players(id) ON DELETE CASCADE,
    FOREIGN KEY (code) REFERENCES skins(code)
);

-- Таблица лидеров: лучший результат игрока на каждом уровне
CREATE OR REPLACE VIEW leaderboard AS
SELECT p.name, r.level, MAX(r.score) AS best_score, MAX(r.max_combo) AS best_combo
FROM records r JOIN players p ON p.id = r.player_id
GROUP BY p.id, p.name, r.level;

INSERT IGNORE INTO achievements (code, title, description) VALUES
 ('first_blood',   'Первая кровь',        'Взорви первого врага'),
 ('eagles_100',    'Гроза орлов',         'Убей 100 орлов'),
 ('foxes_100',     'Лисья шуба',          'Убей 100 лис'),
 ('aliens_50',     'Люди в чёрном',       'Убей 50 пришельцев'),
 ('no_miss',       'Снайпер',             'Пройди уровень без единого промаха'),
 ('all_perfect',   'Метроном',            'Пройди уровень только на PERFECT'),
 ('deaths_50',     'Курица-гриль',        'Умри 50 раз'),
 ('combo_50',      'Комбо-машина',        'Набери комбо 50'),
 ('rage',          'В ярости',            'Войди в режим ярости'),
 ('boss_farmer',   'Прощай, комбайн',     'Победи фермера на 5 уровне'),
 ('boss_ufo',      'День независимости',  'Победи НЛО-матку на 10 уровне'),
 ('space',         'Курица в космосе',    'Доберись до 6 уровня'),
 ('endless_100',   'Бесконечность не предел', 'Продержись 100 жестов в бесконечном режиме'),
 ('rich',          'Золотые яйца',        'Накопи 1000 монет'),
 ('easter_egg',    'Невоспитанный цыплёнок', 'Найди секретный жест');

INSERT IGNORE INTO skins (code, kind, title, price) VALUES
 ('chicken_classic', 'chicken', 'Классика',        0),
 ('chicken_gold',    'chicken', 'Золотой',       300),
 ('chicken_ninja',   'chicken', 'Ниндзя',        500),
 ('chicken_zombie',  'chicken', 'Зомби',         700),
 ('chicken_rainbow', 'chicken', 'Радужный',     1200),
 ('bazooka_classic', 'bazooka', 'Армейская',       0),
 ('bazooka_gold',    'bazooka', 'Золотая',       400),
 ('bazooka_pink',    'bazooka', 'Розовая',       400),
 ('bazooka_plasma',  'bazooka', 'Плазменная',   1000);
