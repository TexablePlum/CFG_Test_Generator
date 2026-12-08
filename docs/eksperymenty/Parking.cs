public static class Parking
{
    public static int Fee(int hours, bool weekend)
    {
        int fee = 2;
        fee += 3 * hours;
        if (weekend && hours >= 3)
            fee -= 4;
        return fee;
    }
}
