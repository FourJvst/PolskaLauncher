package de.polskalauncher;

public final class SmoothAnimation {
    private final long durationNanos;
    private float start;
    private float target;
    private long startedAt;

    public SmoothAnimation(float initialValue, long durationNanos) {
        this.start = initialValue;
        this.target = initialValue;
        this.durationNanos = durationNanos;
    }

    public float update(float nextTarget, long now) {
        float current = start + (target - start) * progress(now - startedAt, durationNanos);
        if (nextTarget != target) {
            start = current;
            target = nextTarget;
            startedAt = now;
        }
        return current;
    }

    public static float progress(long elapsedNanos, long durationNanos) {
        float t = Math.clamp((float) elapsedNanos / durationNanos, 0.0f, 1.0f);
        return t * t * (3.0f - 2.0f * t);
    }
}
