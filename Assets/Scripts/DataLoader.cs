/*
 *  DataLoader: reads the ray-path and heatmap CSVs (Resources/<name>.csv) and holds what is
 *  currently loaded. It draws nothing - Main listens to DataLoaded and rebuilds the visuals.
 *
 *  What can be loaded:
 *    - SetCurrentDataSet(file[, heatmap])  one path file and its heatmap (lessons);
 *    - SetDemoPaths(full, filtered)        the demo's full and/or filtered sets, merged;
 *    - UseDemoFileSet(prefix)              point the demo sets at <prefix>_filtered/_full/_heatmap;
 *    - UseDemoFiles(filtered, full, heatmap) the same with any three files (Lesson 1's MCQ options);
 *    - UseTransmitterSources(sources)      several transmitters at once, each with its own paths,
 *                                          heatmap and message (Design_InterferenceTaskManager).
 *
 *  CSV layouts (the header tells them apart, see IsPowerArrayLayout):
 *    old: Rx_Number,Path_Power_dBm,Interaction_Description,Total_Interactions_for_Path,RSS_dBm,Interaction_Coordinates
 *    new: Rx_Number,Interaction_Description,Total_Interactions_for_Path,RSS_dBm,Interaction_Coordinates,
 *         Path_Power_dBm[,Path_Power_dBm_relative[,RSS_dBm_path_arrival]]
 *  Heatmap CSVs in the old layout are read by column name, so RSS_dBm_path_arrival may follow.
 */

using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class DataLoader : MonoBehaviour
{
    // ---- Configuration (Inspector) ---------------------------------------------------------------
    [SerializeField, Tooltip("Demo filtered paths CSV (no .csv), in Resources")]
    private string csvFile_Demo = "demo_filtered";
    [SerializeField, Tooltip("Demo full paths CSV (no .csv), in Resources")]
    private string csvFile_Demo_full = "demo_full";
    [SerializeField, Tooltip("Heatmap CSV (no .csv) shared by both demo path sets")]
    private string csvFile_Demo_heatmap = "demo_heatmap";

    // demo_full ends its paths at ~1300 sample points across the room, so drawing a receiver at
    // each one would fill the room with antennas.
    [SerializeField, Tooltip("Datasets (no .csv) for which no receiver prefabs are spawned")]
    private string[] datasetsWithoutRxMarkers = { "demo_full", "demo_power_loss" };

    // ---- Loaded data -----------------------------------------------------------------------------
    // The animated paths (one particle each) and the heatmap paths (each ends at a heatmap cell).
    public readonly List<RayPathSet_v2> LoadedRaysPath = new List<RayPathSet_v2>();
    public readonly List<RayPathSet_v2> LoadedHeatmapPath = new List<RayPathSet_v2>();

    // When set, the Tx and Rx markers are placed from these paths instead of LoadedRaysPath. The
    // demo uses its filtered set, so its single receiver is shown even when only the full set (one
    // endpoint per sample point) or nothing is being animated.
    public List<RayPathSet_v2> MarkerPathsOverride { get; private set; }
    public List<RayPathSet_v2> MarkerPaths => MarkerPathsOverride ?? LoadedRaysPath;

    public string CurrentDataSetName { get; private set; }

    // Changes on every load, so per-path state elsewhere can tell it is stale.
    public int DataSetVersion { get; private set; }

    // Raised after every load, once LoadedRaysPath / LoadedHeatmapPath hold the new data.
    public event Action DataLoaded;

    // Which demo path sets are loaded (Design Menu toggles and the demo steps).
    public bool FullPathsVisible { get; private set; }
    public bool FilteredPathsVisible { get; private set; }

    public string DemoCsvFile => csvFile_Demo;

    // No receiver markers for this dataset (see datasetsWithoutRxMarkers).
    public bool SkipRxMarkers =>
        MarkerPathsOverride == null && CurrentDataSetName != null &&
        Array.IndexOf(datasetsWithoutRxMarkers, CurrentDataSetName) >= 0;

    // ---- Multi-transmitter sources ---------------------------------------------------------------
    public struct TransmitterSource
    {
        public string filtered, full, heatmap, message;
        public TransmitterSource(string filtered, string full, string heatmap, string message)
        {
            this.filtered = filtered; this.full = full; this.heatmap = heatmap; this.message = message;
        }
    }

    private List<TransmitterSource> transmitterSources;              // null = the demo files
    private readonly HashSet<string> sourceFullFiles = new HashSet<string>();
    private readonly Dictionary<string, string> sourceMessages = new Dictionary<string, string>();

    // More than one transmitter feeds the heatmap: a cell keeps the max of the nodes' values.
    public bool CombineHeatmapByMax => transmitterSources != null && transmitterSources.Count > 1;

    public bool HasSourceMessages => sourceMessages.Count > 0;

    // The message a path's transmitter carries (TransmitterSource.message), or null.
    public string SourceMessage(RayPathSet_v2 path) =>
        path != null && path.SourceFile != null && sourceMessages.TryGetValue(path.SourceFile, out string m) ? m : null;

    // True for a path loaded from the demo's full set, or from any transmitter's full set.
    public bool IsFullPath(RayPathSet_v2 path) =>
        path != null &&
        (path.SourceFile == csvFile_Demo_full ||
         (path.SourceFile != null && sourceFullFiles.Contains(path.SourceFile)));

    // Rays belonging to one receiver of a multi-Rx dataset (Rx_Number 1, 2, ...).
    public List<RayPathSet_v2> PathsForRx(int rxNum) =>
        LoadedRaysPath.Where(p => p.RxNum == rxNum).ToList();

    // ---- Loading ---------------------------------------------------------------------------------

    // <fileName>.csv with <fileName>_heatmap.csv, or the given heatmap file.
    public void SetCurrentDataSet(string fileName, string heatmapFileName = null)
    {
        FullPathsVisible = fileName == csvFile_Demo_full;
        FilteredPathsVisible = fileName == csvFile_Demo;

        Load(fileName, new[] { fileName }, new[] { heatmapFileName ?? fileName + "_heatmap" }, null);
    }

    // Any combination of the demo's two path sets (or of every transmitter's, with
    // UseTransmitterSources), merged into one animation. Markers come from the filtered sets.
    public void SetDemoPaths(bool full, bool filtered)
    {
        FullPathsVisible = full;
        FilteredPathsVisible = filtered;

        List<string> files = new List<string>();
        List<string> heatmaps = new List<string>();
        List<RayPathSet_v2> markerPaths = new List<RayPathSet_v2>();

        if (transmitterSources != null)
        {
            foreach (TransmitterSource src in transmitterSources)
            {
                if (full) files.Add(src.full);
                if (filtered) files.Add(src.filtered);
                heatmaps.Add(src.heatmap);
                markerPaths.AddRange(ReadPathFile(src.filtered));
            }
        }
        else
        {
            if (full) files.Add(csvFile_Demo_full);
            if (filtered) files.Add(csvFile_Demo);
            heatmaps.Add(csvFile_Demo_heatmap);
            markerPaths.AddRange(ReadPathFile(csvFile_Demo));
        }

        string label = files.Count > 0 ? string.Join("+", files) : "(no demo paths)";
        Load(label, files.ToArray(), heatmaps.ToArray(), markerPaths);
    }

    public void ToggleFullPaths() => SetDemoPaths(!FullPathsVisible, FilteredPathsVisible);
    public void ToggleFilteredPaths() => SetDemoPaths(FullPathsVisible, !FilteredPathsVisible);

    // Point the demo's sets at <prefix>_filtered / _full / _heatmap (e.g. "materials") and reload
    // with the current toggles. Null or empty restores the Inspector's demo files.
    private string inspectorDemo, inspectorDemoFull, inspectorDemoHeatmap;
    public void UseDemoFileSet(string prefix)
    {
        if (string.IsNullOrEmpty(prefix)) UseDemoFiles(null, null, null);
        else UseDemoFiles(prefix + "_filtered", prefix + "_full", prefix + "_heatmap");
    }

    // Point the demo's sets at these files (Resources paths, e.g. "phone_optimization_data/
    // Router_downlink_filtered_case_A") and reload with the current toggles. A null filtered file
    // restores the Inspector's demo files.
    public void UseDemoFiles(string filtered, string full, string heatmap)
    {
        if (inspectorDemo == null)
        {
            inspectorDemo = csvFile_Demo;
            inspectorDemoFull = csvFile_Demo_full;
            inspectorDemoHeatmap = csvFile_Demo_heatmap;
        }

        if (string.IsNullOrEmpty(filtered))
        {
            filtered = inspectorDemo;
            full = inspectorDemoFull;
            heatmap = inspectorDemoHeatmap;
        }

        // Already showing this set: no reload.
        if (filtered == csvFile_Demo && full == csvFile_Demo_full && heatmap == csvFile_Demo_heatmap &&
            LoadedRaysPath.Count > 0)
            return;

        csvFile_Demo = filtered;
        csvFile_Demo_full = full;
        csvFile_Demo_heatmap = heatmap;

        SetDemoPaths(FullPathsVisible, FilteredPathsVisible);
    }

    // Load the given transmitters with the current toggles. Null or empty goes back to the demo.
    public void UseTransmitterSources(IList<TransmitterSource> sources)
    {
        sourceFullFiles.Clear();
        sourceMessages.Clear();

        if (sources == null || sources.Count == 0)
        {
            transmitterSources = null;
        }
        else
        {
            transmitterSources = new List<TransmitterSource>(sources);
            foreach (TransmitterSource src in transmitterSources)
            {
                sourceFullFiles.Add(src.full);
                if (!string.IsNullOrEmpty(src.message))
                {
                    sourceMessages[src.filtered] = src.message;
                    sourceMessages[src.full] = src.message;
                }
            }
        }

        SetDemoPaths(FullPathsVisible, FilteredPathsVisible);
    }

    // Path files merged in order, plus heatmap files merged in order. Each path remembers its file.
    private void Load(string label, string[] pathFiles, string[] heatmapFiles, List<RayPathSet_v2> markerPaths)
    {
        Debug.Log($"DataLoader: loading {label}");
        CurrentDataSetName = label;
        DataSetVersion++;
        MarkerPathsOverride = markerPaths;

        LoadedRaysPath.Clear();
        foreach (string file in pathFiles)
            foreach (RayPathSet_v2 path in ReadPathFile(file))
            {
                path.SourceFile = file;
                LoadedRaysPath.Add(path);
            }

        LoadedHeatmapPath.Clear();
        foreach (string file in heatmapFiles)
            foreach (RayPathSet_v2 path in ReadHeatmapFile(file))
            {
                path.SourceFile = file;
                LoadedHeatmapPath.Add(path);
            }

        DataLoaded?.Invoke();
    }

    // ---- CSV parsing -----------------------------------------------------------------------------

    // Resources/<filename>.csv as lines, or null (logged) when it does not exist.
    private static string[] ReadLines(string filename)
    {
        TextAsset asset = Resources.Load<TextAsset>(filename);
        if (asset == null)
        {
            Debug.LogError($"CSV file '{filename}' not found in Resources folder. Please check the file name and location.");
            return null;
        }
        return asset.text.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
    }

    // A path CSV in either layout. Malformed lines are logged and skipped.
    public static List<RayPathSet_v2> ReadPathFile(string filename)
    {
        List<RayPathSet_v2> paths = new List<RayPathSet_v2>();
        string[] lines = ReadLines(filename);
        if (lines == null || lines.Length == 0) return paths;

        bool powerArrayLayout = IsPowerArrayLayout(lines[0]);
        for (int i = 1; i < lines.Length; i++)
        {
            RayPathSet_v2 path = powerArrayLayout ? ParsePowerArrayLine(lines[i]) : ParseOldLayoutLine(lines[i]);
            if (path != null) paths.Add(path);
        }
        return paths;
    }

    // World position of one receiver in a path CSV: the end of the first path to that Rx_Number.
    public static bool TryReadRxPosition(string filename, int rxNum, out Vector3 position)
    {
        foreach (RayPathSet_v2 path in ReadPathFile(filename))
        {
            if (path.RxNum != rxNum || path.PathPositions == null || path.PathPositions.Count == 0) continue;
            position = path.PathPositions[path.PathPositions.Count - 1];
            return true;
        }
        position = Vector3.zero;
        return false;
    }

    // A heatmap CSV in either layout. Malformed lines are logged and skipped.
    public static List<RayPathSet_v2> ReadHeatmapFile(string filename)
    {
        List<RayPathSet_v2> paths = new List<RayPathSet_v2>();
        string[] lines = ReadLines(filename);
        if (lines == null || lines.Length == 0) return paths;

        bool powerArrayLayout = IsPowerArrayLayout(lines[0]);

        Dictionary<string, int> columns = null;
        if (!powerArrayLayout)
        {
            columns = new Dictionary<string, int>();
            List<string> header = SplitCsvLine(lines[0]);
            for (int c = 0; c < header.Count; c++) columns[header[c].Trim()] = c;
        }

        for (int i = 1; i < lines.Length; i++)
        {
            RayPathSet_v2 path = powerArrayLayout ? ParsePowerArrayLine(lines[i]) : ParseHeatmapLine(lines[i], columns);
            if (path != null) paths.Add(path);
        }
        return paths;
    }

    // In the new layout Path_Power_dBm comes after the coordinates and holds one power per point.
    private static bool IsPowerArrayLayout(string header)
    {
        int coords = header.IndexOf("Interaction_Coordinates", StringComparison.Ordinal);
        int power = header.IndexOf("Path_Power_dBm", StringComparison.Ordinal);
        return coords >= 0 && power > coords;
    }

    private static bool IsSkippable(string line) =>
        string.IsNullOrWhiteSpace(line) || line.TrimStart().StartsWith("//");

    // One data line of the new layout, or null (after logging) if it is malformed.
    private static RayPathSet_v2 ParsePowerArrayLine(string line)
    {
        if (IsSkippable(line)) return null;

        // The coordinates are the only quoted field, and the only one containing commas.
        int q1 = line.IndexOf('"');
        int q2 = q1 >= 0 ? line.IndexOf('"', q1 + 1) : -1;
        if (q2 < 0)
        {
            Debug.LogError($"Missing quoted Interaction_Coordinates in line: {line}");
            return null;
        }

        // Before the quote: Rx_Number, Interaction_Description, Total_Interactions_for_Path, RSS_dBm
        string[] head = line.Substring(0, q1).Split(',');
        // After the quote: "", Path_Power_dBm, [Path_Power_dBm_relative, [RSS_dBm_path_arrival]]
        string[] tail = line.Substring(q2 + 1).Split(',');
        if (head.Length < 4 || tail.Length < 2)
        {
            Debug.LogError($"Line does not have the expected fields: {line}");
            return null;
        }

        RayPathSet_v2 rayPath = new RayPathSet_v2();

        if (!int.TryParse(head[0].Trim(), out rayPath.RxNum))
        {
            Debug.LogError($"Failed to parse RxNum from line: {line}");
            return null;
        }
        rayPath.Interaction_Description = head[1].Trim();
        if (!int.TryParse(head[2].Trim(), out rayPath.Total_Interactions_for_Path))
            Debug.LogError($"Failed to parse Total Interactions for Path from line: {line}");
        if (float.TryParse(head[3].Trim(), out float rss))
            rayPath.TotalPowerNum = rss;

        rayPath.ParsePathPositionsString(line.Substring(q1 + 1, q2 - q1 - 1));

        foreach (string p in tail[1].Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (float.TryParse(p, out float dBm)) rayPath.PathPowers_dBm.Add(dBm);
            else Debug.LogError($"Failed to parse Path_Power_dBm value '{p}' in line: {line}");
        }
        if (rayPath.PathPowers_dBm.Count != rayPath.PathPositions.Count)
        {
            Debug.LogError($"Path has {rayPath.PathPositions.Count} points but {rayPath.PathPowers_dBm.Count} powers; ignoring its powers: {line}");
            rayPath.PathPowers_dBm.Clear();
        }

        // Path_Power_dBm_relative is the old single Path_Power_dBm value (PowerNum).
        if (tail.Length >= 3 && float.TryParse(tail[2].Trim(), out float relative))
            rayPath.PowerNum = relative;

        // Optional RSS_dBm_path_arrival: the receiver's RSS once this path has arrived.
        if (tail.Length >= 4 && float.TryParse(tail[3].Trim(), out float arrival))
            rayPath.ArrivalPower_dBm = arrival;

        return rayPath;
    }

    // One data line of the old layout (positional fields), or null (after logging).
    private static RayPathSet_v2 ParseOldLayoutLine(string line)
    {
        if (IsSkippable(line)) return null;

        string[] fields = line.Split(',');
        if (fields.Length < 5)
        {
            Debug.LogError($"Line does not have enough fields: {line}");
            return null;
        }

        RayPathSet_v2 rayPath = new RayPathSet_v2();

        if (!int.TryParse(fields[0].Trim(), out rayPath.RxNum))
        {
            Debug.LogError($"Failed to parse RxNum from line: {line}");
            return null;
        }
        if (!float.TryParse(fields[1].Trim(), out rayPath.PowerNum))
        {
            Debug.LogError($"Failed to parse Power Num from line: {line}");
            return null;
        }
        rayPath.Interaction_Description = fields[2].Trim();
        if (!int.TryParse(fields[3].Trim(), out rayPath.Total_Interactions_for_Path))
            Debug.LogError($"Failed to parse Total Interactions for Path from line: {line}");
        if (float.TryParse(fields[4].Trim(), out float totalPower))
            rayPath.TotalPowerNum = totalPower;

        string positions = string.Join(",", fields, 5, fields.Length - 5).Trim();
        if (positions.StartsWith("\"") && positions.EndsWith("\""))
            positions = positions.Substring(1, positions.Length - 2);
        rayPath.ParsePathPositionsString(positions);

        return rayPath;
    }

    // One data line of an old-layout heatmap CSV, read by column name, or null (after logging).
    private static RayPathSet_v2 ParseHeatmapLine(string line, Dictionary<string, int> columns)
    {
        if (IsSkippable(line)) return null;

        List<string> fields = SplitCsvLine(line);
        string Field(string name) =>
            columns.TryGetValue(name, out int c) && c < fields.Count ? fields[c].Trim() : null;

        RayPathSet_v2 rayPath = new RayPathSet_v2();

        if (!int.TryParse(Field("Rx_Number"), out rayPath.RxNum))
        {
            Debug.LogError($"Failed to parse RxNum from heatmap line: {line}");
            return null;
        }
        if (!float.TryParse(Field("RSS_dBm"), out rayPath.TotalPowerNum))
        {
            Debug.LogError($"Failed to parse RSS_dBm from heatmap line: {line}");
            return null;
        }
        if (float.TryParse(Field("Path_Power_dBm"), out float pathPower)) rayPath.PowerNum = pathPower;
        if (int.TryParse(Field("Total_Interactions_for_Path"), out int interactions))
            rayPath.Total_Interactions_for_Path = interactions;
        rayPath.Interaction_Description = Field("Interaction_Description") ?? "";
        if (float.TryParse(Field("RSS_dBm_path_arrival"), out float arrival)) rayPath.ArrivalPower_dBm = arrival;

        rayPath.ParsePathPositionsString(Field("Interaction_Coordinates"));
        return rayPath;
    }

    // Splits one CSV line on commas outside double quotes; quotes are removed.
    private static List<string> SplitCsvLine(string line)
    {
        List<string> fields = new List<string>();
        System.Text.StringBuilder current = new System.Text.StringBuilder();
        bool inQuotes = false;

        foreach (char ch in line)
        {
            if (ch == '"') inQuotes = !inQuotes;
            else if (ch == ',' && !inQuotes) { fields.Add(current.ToString()); current.Clear(); }
            else current.Append(ch);
        }
        fields.Add(current.ToString());
        return fields;
    }
}
