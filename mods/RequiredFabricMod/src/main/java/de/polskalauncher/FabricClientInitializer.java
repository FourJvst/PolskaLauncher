package de.polskalauncher;

import net.fabricmc.api.ClientModInitializer;
import net.fabricmc.fabric.api.client.keymapping.v1.KeyMappingHelper;

public final class FabricClientInitializer implements ClientModInitializer {
    @Override
    public void onInitializeClient() {
        KeyMappingHelper.registerKeyMapping(ZeroClientClient.QUICK_MENU);
        KeyMappingHelper.registerKeyMapping(ZeroClientClient.FRIEND_CHAT);
        KeyMappingHelper.registerKeyMapping(ZeroClientClient.CLIENT_SETTINGS);
        KeyMappingHelper.registerKeyMapping(ZeroClientClient.SCREENSHOT_GALLERY);
        KeyMappingHelper.registerKeyMapping(ZeroClientClient.COPY_COORDINATES);
        KeyMappingHelper.registerKeyMapping(ZeroClientClient.RESOURCE_PACKS);
        KeyMappingHelper.registerKeyMapping(ZeroClientClient.HUD_LAYOUT);
    }
}
