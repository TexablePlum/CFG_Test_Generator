public static class Sensor
{
    public static bool Alarm(int x)
    {
        if ((long)x * x == 49)
            return true;
        return false;
    }
}
