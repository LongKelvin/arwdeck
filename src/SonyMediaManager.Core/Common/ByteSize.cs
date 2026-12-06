namespace SonyMediaManager.Core;

public static class ByteSize
{
    public static string Format(long b) =>
        b >= 1L << 30 ? $"{b / (double)(1L << 30):0.00} GB" :
        b >= 1L << 20 ? $"{b / (double)(1L << 20):0.0} MB" :
        $"{b / 1024.0:0} KB";
}
