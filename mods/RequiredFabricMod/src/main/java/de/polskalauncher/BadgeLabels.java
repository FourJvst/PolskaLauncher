package de.polskalauncher;

import java.util.ArrayList;
import java.util.List;

public final class BadgeLabels {
    private BadgeLabels() {}

    public static List<String> confirmed(int badges) {
        if ((badges & 4) != 0) return List.of("PolskaAdmin");
        if ((badges & 2) != 0) return List.of("UNC");
        if ((badges & 1) != 0) return List.of("POLSKA");
        return List.of();
    }
}
