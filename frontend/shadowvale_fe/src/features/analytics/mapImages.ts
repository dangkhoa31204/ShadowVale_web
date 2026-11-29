// Top-down pictures of the game's maps for the difficulty heat map. They come from the Unity tool
// ShadowVale > Telemetry > Capture Map Images For Web (MapTopDownCapture.cs): copy its <map code>.jpg and
// <map code>.json into src/assets/maps. The JSON holds the world bounds the picture covers (X right, Z up).
export type MapImage = { url: string; minX: number; maxX: number; minZ: number; maxZ: number };

type Bounds = { mapCode: string; minX: number; maxX: number; minZ: number; maxZ: number };

const pictures = import.meta.glob<string>('../../assets/maps/*.jpg', { eager: true, import: 'default', query: '?url' });
const bounds = import.meta.glob<Bounds>('../../assets/maps/*.json', { eager: true, import: 'default' });

const images: Record<string, MapImage> = {};
for (const [path, b] of Object.entries(bounds)) {
  const url = pictures[path.replace(/\.json$/, '.jpg')];
  if (url && [b.minX, b.maxX, b.minZ, b.maxZ].every(Number.isFinite) && b.maxX > b.minX && b.maxZ > b.minZ)
    images[b.mapCode] = { url, minX: b.minX, maxX: b.maxX, minZ: b.minZ, maxZ: b.maxZ };
}

// Tra anh map theo ma scene.
export const mapImage = (mapCode: string): MapImage | undefined => images[mapCode];
