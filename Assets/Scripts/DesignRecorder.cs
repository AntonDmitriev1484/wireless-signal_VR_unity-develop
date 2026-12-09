/*
 *  DesignRecorder: researcher tool that records the WiViz design-study clips.
 *
 *  In Play mode press F8. For each clip below it sets the variant and path sets, shows power as
 *  colour, hides the CrosshairCanvas, puts the camera back at its start pose, starts the animation and writes CLIP_SECONDS
 *  of frames (at FPS, using Time.captureFramerate so timing is exact however slowly frames are
 *  saved) to <project>/Recordings/<clip>/frame_00000.png. Convert the frames to video/GIF
 *  afterwards (e.g. with ffmpeg). Press F8 again to stop early.
 *
 *  Added by Main.Start next to the DesignMenu.
 */

using System.Collections;
using System.IO;
using UnityEngine;
using UnityEngine.InputSystem;

public class DesignRecorder : MonoBehaviour
{
    private const int FPS = 30;
    private const float CLIP_SECONDS = 12f;
    private const int SETTLE_FRAMES = 10;   // frames after loading a setup before Play

    private struct Clip
    {
        public string name;
        public bool full, filtered;
        public int variant;     // index into Main.Variants
        public Clip(string name, bool full, bool filtered, int variant)
        { this.name = name; this.full = full; this.filtered = filtered; this.variant = variant; }
    }

    private static readonly Clip[] Clips =
    {
        new Clip("filtered_only",              false, true, 0),  // Main
        new Clip("mixed",                      true,  true, 1),  // Main2
        new Clip("mixed_animate_rays",         true,  true, 2),  // Main3
        new Clip("mixed_animate_heatmap",      true,  true, 3),  // Main4
        new Clip("mixed_animate_rays_heatmap", true,  true, 4),  // Main5
        new Clip("full",                       true,  true, 0),  // Main
    };

    private Main main;
    private Transform player, cam;
    private Vector3 playerPos, camLocalPos;
    private Quaternion playerRot, camLocalRot;
    private Coroutine running;
    private GameObject crosshair;          // CrosshairCanvas, hidden while recording
    private bool crosshairWasActive;
    private bool posing;

    public void Initialize(Main main)
    {
        this.main = main;
        GameObject p = GameObject.Find("Player");
        if (p == null) return;
        player = p.transform;
        cam = player.Find("Camera");
        // Called from Main.Start, before any Update: this is the scene's start pose.
        playerPos = player.position;
        playerRot = player.rotation;
        if (cam != null) { camLocalPos = cam.localPosition; camLocalRot = cam.localRotation; }
    }

    private void Update()
    {
        Keyboard keyboard = Keyboard.current;
        if (keyboard == null || !keyboard.f8Key.wasPressedThisFrame || main == null) return;

        if (running != null) { StopCoroutine(running); Finish(); Debug.Log("[DesignRecorder] stopped"); }
        else running = StartCoroutine(RecordAll());
    }

    private void LateUpdate()
    {
        if (posing) ApplyStartPose();
    }

    private IEnumerator RecordAll()
    {
        string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "Recordings"));
        SetPlayerControl(false);
        HideCrosshair();
        posing = true;
        Time.captureFramerate = FPS;

        foreach (Clip clip in Clips)
        {
            Debug.Log($"[DesignRecorder] {clip.name}: full={clip.full} filtered={clip.filtered} variant={Main.Variants[clip.variant].Name}");

            main.SetVariant(clip.variant);
            main.SetParticleRenderMode(Main.ParticleRenderMode.Color);
            main.SetDemoPaths(clip.full, clip.filtered);   // reloads; animation paused at the router
            if (main.HeatmapShown) main.ClearHeatmap();    // only the animated-heatmap variants show it
            ApplyStartPose();

            for (int i = 0; i < SETTLE_FRAMES; i++) yield return null;

            if (main.IsAnyAnimationPlaying) main.RayPlayPause();
            main.Restart();
            main.RayPlayPause();

            string dir = Path.Combine(root, clip.name);
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);

            int frames = Mathf.RoundToInt(CLIP_SECONDS * FPS);
            for (int f = 0; f < frames; f++)
            {
                yield return new WaitForEndOfFrame();
                Texture2D tex = ScreenCapture.CaptureScreenshotAsTexture();
                File.WriteAllBytes(Path.Combine(dir, $"frame_{f:D5}.png"), tex.EncodeToPNG());
                Destroy(tex);
            }

            if (main.IsAnyAnimationPlaying) main.RayPlayPause();
            Debug.Log($"[DesignRecorder] wrote {frames} frames to {dir}");
        }

        Finish();
        Debug.Log($"[DesignRecorder] done: {root}");
    }

    private void Finish()
    {
        Time.captureFramerate = 0;
        posing = false;
        SetPlayerControl(true);
        RestoreCrosshair();
        running = null;
    }

    private void HideCrosshair()
    {
        // GameObject.Find only sees active objects, so look it up once while it is still visible.
        if (crosshair == null) crosshair = GameObject.Find("CrosshairCanvas");
        if (crosshair == null) { Debug.LogWarning("[DesignRecorder] CrosshairCanvas not found"); return; }
        crosshairWasActive = crosshair.activeSelf;
        crosshair.SetActive(false);
    }

    private void RestoreCrosshair()
    {
        if (crosshair != null) crosshair.SetActive(crosshairWasActive);
    }

    private void ApplyStartPose()
    {
        if (player == null) return;
        player.SetPositionAndRotation(playerPos, playerRot);
        if (cam != null) { cam.localPosition = camLocalPos; cam.localRotation = camLocalRot; }
    }

    private void SetPlayerControl(bool on)
    {
        if (player == null) return;
        PlayerController pc = player.GetComponent<PlayerController>();
        if (pc != null) pc.enabled = on;
        CharacterController cc = player.GetComponent<CharacterController>();
        if (cc != null) cc.enabled = on;
    }
}
