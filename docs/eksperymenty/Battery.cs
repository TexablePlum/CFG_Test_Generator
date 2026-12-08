public static class Battery
{
    public static int Cycles(int charge, int demand)
    {
        if (demand <= 0)
            throw new System.ArgumentOutOfRangeException();
        int cycles = 0;
        while (charge >= demand && cycles < 4)
        {
            charge -= demand;
            cycles++;
        }
        return cycles;
    }
}
