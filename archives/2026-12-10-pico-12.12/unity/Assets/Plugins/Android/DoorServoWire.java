package com.suzume.door;

public final class DoorServoWire {
    private DoorServoWire() {}

    public static boolean accepts(String line) {
        if (line == null || line.length() > 64) return false;
        if (line.matches("[1-9][0-9]{0,4}\\|1\\|(?:[HRQSL]|A\\|[0-9]{3,4}\\|[0-9]{3,4}|M\\|[0-9]{3,4}\\|[0-9]{2,4})\\n")) return true;
        if (!line.matches("[1-9][0-9]{0,4}\\|1\\|(?:T\\|[1-478]|G\\|[78]|N\\|[0-9]{4}\\|[0-9]{1,3}\\|[0-9]{3,6})\\n")) return false;
        String[] fields = line.trim().split("\\|");
        if (Integer.parseInt(fields[0]) > 65535) return false;
        if (!fields[2].equals("N")) return true;
        int speed = Integer.parseInt(fields[3]);
        int seconds = Integer.parseInt(fields[4]);
        int stopMilliseconds = Integer.parseInt(fields[5]);
        return speed >= 1501 && speed <= 2500 && seconds >= 1 && seconds <= 300
            && stopMilliseconds >= 100 && stopMilliseconds <= 300000
            && seconds == (stopMilliseconds + 999) / 1000;
    }
}
