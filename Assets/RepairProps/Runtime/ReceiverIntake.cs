namespace BorderRepair.RepairProps
{
    internal static class ReceiverIntake
    {
        public const string Customer = "小遥 · 三号管廊夜班巡检";
        public const int CallMinute = 23 * 60 + 17;
        public const string CallTime = "23:17";
        public const float CallHour = CallMinute / 60f;
        public const string ChannelLabel = "旧船 07-B · 哥";
        public const string ScheduleLabel = "守候";
        public const string LastSignal = "末次 · · ━";

        internal static string FormatMinute(int minute) => $"{minute / 60:00}:{minute % 60:00}";
        public const string Statement =
            "机子能亮，开机全是沙沙声。昨晚天线线一勾就摔了。它以前还泡过海水。\n" +
            "频道别清。十一点十七分那个时段，也帮我留着。\n" +
            "十一点前能拿吗？我就在这儿等。";
    }
}
