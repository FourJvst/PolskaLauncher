package de.polskalauncher;

import com.mojang.blaze3d.platform.InputConstants;
import net.minecraft.client.KeyMapping;
import net.minecraft.resources.Identifier;

public final class ZeroClientClient {
    private static final KeyMapping.Category CATEGORY = KeyMapping.Category.register(
            Identifier.fromNamespaceAndPath("polskalauncher", "controls"));

    public static final KeyMapping QUICK_MENU = mapping("quick_menu", InputConstants.KEY_F6);
    public static final KeyMapping FRIEND_CHAT = mapping("friend_chat", InputConstants.KEY_F7);
    public static final KeyMapping CLIENT_SETTINGS = mapping("client_settings", InputConstants.KEY_F8);
    public static final KeyMapping SCREENSHOT_GALLERY = mapping("screenshot_gallery", -1);
    public static final KeyMapping COPY_COORDINATES = mapping("copy_coordinates", -1);
    public static final KeyMapping RESOURCE_PACKS = mapping("resource_packs", -1);
    public static final KeyMapping HUD_LAYOUT = mapping("hud_layout", -1);

    private static KeyMapping mapping(String name, int defaultKey) {
        return new KeyMapping("key.polskalauncher." + name, defaultKey, CATEGORY);
    }
}
