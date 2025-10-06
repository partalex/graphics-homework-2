using UnityEngine;

public class Chunk : MonoBehaviour
{
    [Header("Settings")]
    public int numPointsPerAxis = 30;
    public float boundsSize = 150;
    public float isoLevel = 0;
    public Vector3Int coord;
    public Vector3 offset = Vector3.zero;

    [Header("References")]
    public DensityGenerator densityGenerator;
    public Material material;
    public ComputeShader marchingCubesShader;
    public ComputeShader uploadDensityShader;

    // Keep the 3D texture for the custom brush functionality
    [HideInInspector] public RenderTexture densityTexture3D;

    // Existing properties
    [HideInInspector] public Mesh mesh;
    private MeshFilter meshFilter;
    private MeshRenderer meshRenderer;
    private MeshCollider meshCollider;
    private bool generateCollider = true;

    // Compute buffers
    private ComputeBuffer triangleBuffer;
    private ComputeBuffer pointsBuffer;
    private ComputeBuffer triCountBuffer;
    
    private const int ThreadGroupSize = 8;

    void Awake()
    {
        // Only set up and generate mesh in Play mode
        if (Application.isPlaying) {
            SetUpComponents();
            CreateBuffers();
            GenerateMesh();
        }
    }

    void OnDestroy()
    {
        ReleaseBuffers();
    }

    public void SetUpComponents()
    {
        meshFilter = GetComponent<MeshFilter>();
        meshRenderer = GetComponent<MeshRenderer>();
        meshCollider = GetComponent<MeshCollider>();

        if (!meshFilter)
        {
            meshFilter = gameObject.AddComponent<MeshFilter>();
        }

        if (meshRenderer == null)
        {
            meshRenderer = gameObject.AddComponent<MeshRenderer>();
        }

        if (meshCollider == null && generateCollider)
        {
            meshCollider = gameObject.AddComponent<MeshCollider>();
        }

        mesh = meshFilter.sharedMesh;
        if (mesh == null)
        {
            mesh = new Mesh();
            mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            meshFilter.sharedMesh = mesh;
        }

        meshRenderer.material = material;
    }

    void CreateBuffers()
    {
        int pointsPerAxis = Mathf.Max(2, numPointsPerAxis);
        int numPoints = pointsPerAxis * pointsPerAxis * pointsPerAxis;
        int numVoxelsPerAxis = pointsPerAxis - 1;
        int numVoxels = numVoxelsPerAxis * numVoxelsPerAxis * numVoxelsPerAxis;
        int maxTriangleCount = numVoxels * 5;

        // Check if buffer size would exceed maximum allowed
        long requiredSize = (long)maxTriangleCount * sizeof(float) * 3 * 3;
        if (requiredSize > 2L * 1024 * 1024 * 1024)
        {
            Debug.LogError($"Triangle buffer size would exceed maximum allowed. Reducing resolution.");
            numPointsPerAxis = Mathf.FloorToInt(numPointsPerAxis * 0.8f);
            pointsPerAxis = Mathf.Max(2, numPointsPerAxis);
            numPoints = pointsPerAxis * pointsPerAxis * pointsPerAxis;
            numVoxelsPerAxis = pointsPerAxis - 1;
            numVoxels = numVoxelsPerAxis * numVoxelsPerAxis * numVoxelsPerAxis;
            maxTriangleCount = numVoxels * 5;
        }

        // Create the 3D density texture
        if (densityTexture3D != null)
        {
            if (densityTexture3D.IsCreated()) densityTexture3D.Release();
            DestroyImmediate(densityTexture3D);
        }

        densityTexture3D = new RenderTexture(pointsPerAxis, pointsPerAxis, 0)
        {
            dimension = UnityEngine.Rendering.TextureDimension.Tex3D,
            volumeDepth = pointsPerAxis,
            enableRandomWrite = true,
            format = RenderTextureFormat.ARGBFloat
        };
        densityTexture3D.Create();

        // Create compute buffers
        ReleaseBuffers();
        
        triangleBuffer = new ComputeBuffer(maxTriangleCount, sizeof(float) * 3 * 3, ComputeBufferType.Append);
        pointsBuffer = new ComputeBuffer(numPoints, sizeof(float) * 4);
        triCountBuffer = new ComputeBuffer(1, sizeof(int), ComputeBufferType.Raw);
    }

    void ReleaseBuffers()
    {
        if (triangleBuffer != null)
        {
            triangleBuffer.Release();
            triangleBuffer = null;
        }
        
        if (pointsBuffer != null)
        {
            pointsBuffer.Release();
            pointsBuffer = null;
        }
        
        if (triCountBuffer != null)
        {
            triCountBuffer.Release();
            triCountBuffer = null;
        }
    }

    public void GenerateMesh()
    {
        if (densityGenerator == null || marchingCubesShader == null || uploadDensityShader == null)
        {
            Debug.LogError("Missing required components on Chunk");
            return;
        }

        // Generate density field
        int pointsPerAxis = Mathf.Max(2, numPointsPerAxis);
        float pointSpacing = boundsSize / (pointsPerAxis - 1);
        Vector3 centre = transform.position;

        try {
            // Generate density values and store in pointsBuffer
            if (pointsBuffer == null)
            {
                CreateBuffers();
            }
            
            // Make sure we have a valid points buffer
            if (pointsBuffer == null)
            {
                Debug.LogError("Failed to create points buffer");
                return;
            }
            
            // Generate density values and store in pointsBuffer
            var result = densityGenerator.Generate(pointsBuffer, pointsPerAxis, boundsSize, Vector3.one * boundsSize, centre, offset, pointSpacing);
            
            // If the result is null, something went wrong
            if (result == null)
            {
                Debug.LogError("Density generation failed (null result)");
                return;
            }
            
            // Update our buffer reference in case a new one was returned
            pointsBuffer = result;

            // Upload density values to 3D texture
            if (densityTexture3D == null)
            {
                Debug.LogError("Density texture is null");
                return;
            }
            
            uploadDensityShader.SetBuffer(0, "points", pointsBuffer);
            uploadDensityShader.SetTexture(0, "Result", densityTexture3D);
            uploadDensityShader.SetInt("numPointsPerAxis", pointsPerAxis);
            uploadDensityShader.SetInts("chunkCoord", coord.x, coord.y, coord.z);

            int groups = Mathf.CeilToInt(pointsPerAxis / 8f);
            uploadDensityShader.Dispatch(0, groups, groups, groups);

            // Generate mesh using marching cubes
            CreateMeshFromDensity();
        }
        catch (System.Exception e)
        {
            Debug.LogError("Error in GenerateMesh: " + e.Message);
        }
    }

    public void UpdateMesh()
    {
        // This updates the mesh without regenerating density values
        CreateMeshFromDensity();
    }

    private void CreateMeshFromDensity()
    {
        int pointsPerAxis = Mathf.Max(2, numPointsPerAxis);
        int numVoxelsPerAxis = pointsPerAxis - 1;
        int numThreadsPerAxis = Mathf.CeilToInt(numVoxelsPerAxis / (float)ThreadGroupSize);

        triangleBuffer.SetCounterValue(0);

        // Bind resources and uniforms to the marching cubes kernel
        marchingCubesShader.SetTexture(0, "densityTex", densityTexture3D);
        marchingCubesShader.SetBuffer(0, "triangles", triangleBuffer);
        marchingCubesShader.SetInt("numPointsPerAxis", pointsPerAxis);
        marchingCubesShader.SetFloat("isoLevel", isoLevel);
        marchingCubesShader.SetInts("chunkCoord", coord.x, coord.y, coord.z);

        // Generate triangles
        marchingCubesShader.Dispatch(0, numThreadsPerAxis, numThreadsPerAxis, numThreadsPerAxis);

        // Get triangle count
        ComputeBuffer.CopyCount(triangleBuffer, triCountBuffer, 0);
        int[] triCountArray = { 0 };
        triCountBuffer.GetData(triCountArray);
        int numTris = triCountArray[0];

        if (numTris > 0)
        {
            // Get triangle data
            Triangle[] tris = new Triangle[numTris];
            triangleBuffer.GetData(tris, 0, 0, numTris);

            mesh.Clear();

            var vertices = new Vector3[numTris * 3];
            var meshTriangles = new int[numTris * 3];
            var colors = new Color[numTris * 3];

            // Find height range for coloring
            float minHeight = float.MaxValue;
            float maxHeight = float.MinValue;

            for (int i = 0; i < numTris; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    float y = tris[i][j].y;
                    minHeight = Mathf.Min(minHeight, y);
                    maxHeight = Mathf.Max(maxHeight, y);
                }
            }

            float heightRange = Mathf.Max(0.1f, maxHeight - minHeight);

            for (int i = 0; i < numTris; i++)
            {
                for (int j = 0; j < 3; j++)
                {
                    meshTriangles[i * 3 + j] = i * 3 + j;
                    vertices[i * 3 + j] = tris[i][j];
                    
                    // Calculate color based on height
                    float normalizedHeight = (tris[i][j].y - minHeight) / heightRange;
                    colors[i * 3 + j] = Color.HSVToRGB(normalizedHeight * 0.83f, 1.0f, 1.0f);
                }
            }

            mesh.vertices = vertices;
            mesh.triangles = meshTriangles;
            mesh.colors = colors;
            mesh.RecalculateNormals();
            
            if (generateCollider && meshCollider != null)
            {
                meshCollider.sharedMesh = mesh;
            }
        }
    }
    
// Add this method to your Chunk class
    public void RequestMeshUpdate()
    {
        // Only process mesh updates in Play mode
        if (Application.isPlaying) {
            SetUpComponents();
            CreateBuffers();
            GenerateMesh();
        }
    }
    

    private struct Triangle
    {
        public Vector3 a;
        public Vector3 b;
        public Vector3 c;

        public Vector3 this[int i]
        {
            get
            {
                switch (i)
                {
                    case 0: return a;
                    case 1: return b;
                    default: return c;
                }
            }
        }
    }
}
