using UnityEngine;

public class TerrainTool : MonoBehaviour
{
    [Header("Terrain Settings")]
    [SerializeField, Range(8, 180)] private int _numPointsPerAxis = 32;
    [SerializeField] private float _terrainHeight = 20f;
    [SerializeField] private int _seed = 42;

    [Header("Brush Settings")]
    public float brushRadius = 2f;
    public float densityDelta = 1f;
    public GameObject brushVisualPrefab;

    [Header("References")]
    public Chunk terrainChunk;
    public ComputeShader readDensityShader;
    public ComputeShader densityGeneratorShader;

    private GameObject _brushVisual;
    private Camera _camera;
    private bool _terrainGenerated = false;

    void Start()
    {
        // Only generate terrain when entering Play mode
        if (Application.isPlaying)
        {
            _camera = Camera.main;
            if (_camera == null)
            {
                _camera = FindObjectOfType<Camera>();
            }

            if (brushVisualPrefab && _brushVisual == null)
            {
                _brushVisual = Instantiate(brushVisualPrefab, null);
                _brushVisual.transform.localScale = Vector3.one * brushRadius * 2f;
            }

            // Generate terrain only in Play mode
            GenerateTerrain();
        }
    }

    public void GenerateTerrain()
    {
        if (terrainChunk == null)
        {
            Debug.LogError("TerrainChunk reference is missing!");
            return;
        }

        terrainChunk.numPointsPerAxis = _numPointsPerAxis;

        try
        {
            // Create or get the NoiseDensity component
            NoiseDensity noiseDensity = terrainChunk.GetComponent<NoiseDensity>();
            if (noiseDensity == null)
            {
                noiseDensity = terrainChunk.gameObject.AddComponent<NoiseDensity>();
                terrainChunk.densityGenerator = noiseDensity;
            }
            
            // Always make sure the shader is assigned
            if (noiseDensity.densityShader == null && densityGeneratorShader != null)
            {
                noiseDensity.densityShader = Instantiate(densityGeneratorShader);
            }

            // Verify shader was assigned correctly
            if (noiseDensity.densityShader == null)
            {
                Debug.LogError("Failed to assign compute shader to NoiseDensity");
                return;
            }

            // Set parameters
            noiseDensity.seed = _seed;
            noiseDensity.noiseWeight = _terrainHeight * 0.8f;
            
            // Generate the mesh
            terrainChunk.RequestMeshUpdate();
            _terrainGenerated = true;
        }
        catch (System.Exception e)
        {
            Debug.LogError("Error generating terrain: " + e.Message);
            _terrainGenerated = false;
        }
    }

    void Update()
    {
        // Allow regenerating terrain with G key
        if (Input.GetKeyDown(KeyCode.G))
        {
            _seed = Random.Range(0, 10000);
            Debug.Log("Generating new terrain with seed: " + _seed);
            GenerateTerrain();
        }

        // Handle brush and editing
        if (_terrainGenerated && _camera)
        {
            Ray ray = _camera.ScreenPointToRay(Input.mousePosition);

            bool hitSomething = false;
            RaycastHit hit;
            float maxDistance = 100f;

            if (Physics.Raycast(ray, out hit, maxDistance))
            {
                hitSomething = true;
            }

            if (!hitSomething)
            {
                Vector3 direction = ray.direction.normalized;
                float stepSize = 2.0f;
                int maxSteps = 50;

                for (int i = 1; i <= maxSteps; i++)
                {
                    Vector3 pointPosition = ray.origin + direction * (i * stepSize);
                    if (IsPointInEditableArea(pointPosition))
                    {
                        hitSomething = true;
                        hit.point = pointPosition;
                        break;
                    }
                }
            }

            if (hitSomething)
            {
                if (_brushVisual)
                {
                    _brushVisual.SetActive(true);
                    _brushVisual.transform.position = hit.point;
                    _brushVisual.transform.localScale = Vector3.one * (brushRadius * 2f);
                }

                if (Input.GetMouseButton(0))
                    ApplyBrush(hit.point, densityDelta);
                if (Input.GetMouseButton(1))
                    ApplyBrush(hit.point, -densityDelta);
            }
            else
            {
                if (_brushVisual)
                    _brushVisual.SetActive(false);
            }
        }

        // Brush size controls
        if (Input.GetKey(KeyCode.Equals)) brushRadius += Time.deltaTime * 2f;
        if (Input.GetKey(KeyCode.Minus)) brushRadius = Mathf.Max(0.1f, brushRadius - Time.deltaTime * 2f);
    }

    bool IsPointInEditableArea(Vector3 point)
    {
        if (terrainChunk == null) return false;

        // Check if the point is within the chunk bounds
        Vector3 chunkCenter = terrainChunk.transform.position;
        float halfSize = terrainChunk.boundsSize * 0.5f;

        return (point.x >= chunkCenter.x - halfSize && point.x <= chunkCenter.x + halfSize &&
                point.y >= chunkCenter.y - halfSize && point.y <= chunkCenter.y + halfSize &&
                point.z >= chunkCenter.z - halfSize && point.z <= chunkCenter.z + halfSize);
    }

    void ApplyBrush(Vector3 center, float delta)
    {
        if (terrainChunk == null || terrainChunk.uploadDensityShader == null || terrainChunk.densityTexture3D == null)
            return;

        int pointsPerAxis = _numPointsPerAxis;
        float boundsSize = terrainChunk.boundsSize;
        float spacing = boundsSize / (pointsPerAxis - 1);

        // Check if the buffer would exceed size limits
        long bufferSize = (long)pointsPerAxis * pointsPerAxis * pointsPerAxis * sizeof(float) * 4;
        if (bufferSize > 2L * 1024 * 1024 * 1024) {
            Debug.LogWarning("Brush operation would exceed buffer limits. Try reducing terrain resolution.");
            return;
        }

        ComputeBuffer pointsBuffer = new ComputeBuffer(pointsPerAxis * pointsPerAxis * pointsPerAxis, sizeof(float) * 4);

        // Create temporary texture to read from
        RenderTexture tempRT = RenderTexture.GetTemporary(
            terrainChunk.densityTexture3D.width,
            terrainChunk.densityTexture3D.height,
            0,
            terrainChunk.densityTexture3D.format);
        tempRT.dimension = UnityEngine.Rendering.TextureDimension.Tex3D;
        tempRT.volumeDepth = terrainChunk.densityTexture3D.volumeDepth;
        tempRT.enableRandomWrite = true;
        tempRT.Create();

        Graphics.CopyTexture(terrainChunk.densityTexture3D, tempRT);

        // Read density values
        readDensityShader.SetBuffer(0, "points", pointsBuffer);
        readDensityShader.SetTexture(0, "DensityTexture", tempRT);
        readDensityShader.SetInts("chunkCoord", terrainChunk.coord.x, terrainChunk.coord.y, terrainChunk.coord.z);
        readDensityShader.SetInt("numPointsPerAxis", pointsPerAxis);

        int groups = Mathf.CeilToInt(pointsPerAxis / 8f);
        readDensityShader.Dispatch(0, groups, groups, groups);

        Vector4[] points = new Vector4[pointsPerAxis * pointsPerAxis * pointsPerAxis];
        pointsBuffer.GetData(points);

        RenderTexture.ReleaseTemporary(tempRT);

        bool modified = false;
        float baseStrength = 5.0f;

        // Modify density values within brush radius
        for (int i = 0; i < points.Length; i++)
        {
            Vector3 pos = new Vector3(points[i].x, points[i].y, points[i].z);
            float distSqr = (pos - center).sqrMagnitude;
            if (distSqr <= brushRadius * brushRadius)
            {
                float t = distSqr / (brushRadius * brushRadius);
                float falloff = 1 - t * t;
                points[i].w += delta * falloff * baseStrength;
                modified = true;
            }
        }

        if (modified)
        {
            pointsBuffer.SetData(points);
            var upload = terrainChunk.uploadDensityShader;
            upload.SetBuffer(0, "points", pointsBuffer);
            upload.SetTexture(0, "Result", terrainChunk.densityTexture3D);
            upload.SetInts("chunkCoord", terrainChunk.coord.x, terrainChunk.coord.y, terrainChunk.coord.z);
            upload.SetInt("numPointsPerAxis", pointsPerAxis);

            upload.Dispatch(0, groups, groups, groups);

            terrainChunk.UpdateMesh();
        }

        pointsBuffer.Release();
    }

#if UNITY_EDITOR
    // This ensures our values get updated in the editor too
    private void OnValidate()
    {
        // Only regenerate the terrain if we're in Play mode
        if (Application.isPlaying)
        {
            RegenerateIfInitialized();
        }
    }
#endif

    // Add this method to handle safe terrain regeneration
    private void RegenerateIfInitialized()
    {
        if (_terrainGenerated && terrainChunk != null)
        {
            // Only regenerate if we already have created the terrain once
            try
            {
                GenerateTerrain();
            }
            catch (System.Exception e)
            {
                Debug.LogError("Error regenerating terrain: " + e.Message);
            }
        }
    }
}
