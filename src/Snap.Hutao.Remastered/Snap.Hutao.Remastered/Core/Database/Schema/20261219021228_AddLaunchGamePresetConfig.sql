CREATE TABLE "launch_game_preset_config" (
    "InnerId" TEXT NOT NULL CONSTRAINT "PK_launch_game_preset_config" PRIMARY KEY,
    "Name" TEXT NOT NULL,
    "IsActive" INTEGER NOT NULL,
    "SettingsJson" TEXT NOT NULL
);
