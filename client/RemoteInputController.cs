using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace RemoteEye.Client;

public static class RemoteInputController
{
    private const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
    private const uint MOUSEEVENTF_LEFTUP = 0x0004;
    private const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
    private const uint MOUSEEVENTF_RIGHTUP = 0x0010;
    private const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
    private const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
    private const uint KEYEVENTF_KEYUP = 0x0002;
    private const uint MOUSEEVENTF_WHEEL = 0x0800;

    private static readonly object keyLock = new();
    private static readonly HashSet<int> pressedKeys = new();

    [DllImport("user32.dll")]
    private static extern bool SetCursorPos(int x, int y);

    [DllImport("user32.dll")]
    private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

    [DllImport("user32.dll")]
    private static extern void keybd_event(byte virtualKey, byte scanCode, uint flags, UIntPtr extraInfo);

    public static void MoveMouse(double normalizedX, double normalizedY)
    {
        if (double.IsNaN(normalizedX) || double.IsNaN(normalizedY) ||
            double.IsInfinity(normalizedX) || double.IsInfinity(normalizedY))
            return;

        normalizedX = Math.Clamp(normalizedX, 0, 1);
        normalizedY = Math.Clamp(normalizedY, 0, 1);

        Screen screen = Screen.PrimaryScreen ?? Screen.AllScreens[0];
        int x = screen.Bounds.Left + (int)(normalizedX * (screen.Bounds.Width - 1));
        int y = screen.Bounds.Top + (int)(normalizedY * (screen.Bounds.Height - 1));
        SetCursorPos(x, y);
    }

    public static void MouseClick(string button)
    {
        uint down;
        uint up;

        switch (button.ToLowerInvariant())
        {
            case "left": down = MOUSEEVENTF_LEFTDOWN; up = MOUSEEVENTF_LEFTUP; break;
            case "right": down = MOUSEEVENTF_RIGHTDOWN; up = MOUSEEVENTF_RIGHTUP; break;
            case "middle": down = MOUSEEVENTF_MIDDLEDOWN; up = MOUSEEVENTF_MIDDLEUP; break;
            default: return;
        }

        mouse_event(down, 0, 0, 0, UIntPtr.Zero);
        mouse_event(up, 0, 0, 0, UIntPtr.Zero);
    }

    public static void MouseScroll(int delta)
    {
        int safeDelta = Math.Clamp(delta, -1200, 1200);
        if (safeDelta == 0) return;
        mouse_event(MOUSEEVENTF_WHEEL, 0, 0, unchecked((uint)safeDelta), UIntPtr.Zero);
    }

    public static void KeyDown(int virtualKey)
    {
        if (virtualKey < 1 || virtualKey > 255) return;

        lock (keyLock)
        {
            if (!pressedKeys.Add(virtualKey)) return;
            keybd_event((byte)virtualKey, 0, 0, UIntPtr.Zero);
        }
    }

    public static void KeyUp(int virtualKey)
    {
        if (virtualKey < 1 || virtualKey > 255) return;

        lock (keyLock)
        {
            if (!pressedKeys.Remove(virtualKey)) return;
            keybd_event((byte)virtualKey, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }
    }

    public static void ReleaseAllKeys()
    {
        lock (keyLock)
        {
            foreach (int key in pressedKeys)
                keybd_event((byte)key, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);

            pressedKeys.Clear();
        }
    }
}
