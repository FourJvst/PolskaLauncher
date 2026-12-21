package de.polskalauncher.mixin;

import java.lang.reflect.Method;
import net.minecraft.network.chat.Component;
import net.minecraft.network.chat.MutableComponent;

public final class BadgeAppearanceTest {
    public static void main(String[] args) throws Exception {
        Method append = AvatarRendererMixin.class.getDeclaredMethod(
                "polska$appendBadge", MutableComponent.class, String.class);
        append.setAccessible(true);

        MutableComponent unc = Component.empty();
        append.invoke(null, unc, "UNC");
        check(unc.getString().equals("UNC"), "UNC has no eagle or extra space");
        check(unc.getSiblings().size() == 3, "UNC has one colored component per letter");
        int[] colors = { 0x102A66, 0x17418A, 0x235AA8 };
        for (int i = 0; i < colors.length; i++) {
            check(unc.getSiblings().get(i).getStyle().getColor().getValue() == colors[i],
                    "UNC gradient color " + i);
        }

        MutableComponent admin = Component.empty();
        append.invoke(null, admin, "PolskaAdmin");
        check(admin.getString().equals("\uE001 PolskaAdmin"), "admin badge uses Poland flag");
    }

    private static void check(boolean condition, String message) {
        if (!condition) throw new AssertionError(message);
    }
}
