export type ThemeId = 'oled' | 'graphite' | 'paper' | 'nordic' | 'frosted' | 'monochrome';

export type AppTabId = 'TabHome' | 'TabLiked' | 'TabSaved' | 'TabSettings' | 'TabPersonalize';

export type StudioMode = 'preview' | 'code' | 'build';

export type MediaTypeFilter = 'all' | 'photo' | 'video';

export type HomeViewMode = 'grid' | 'tiles' | 'compact' | 'list';

export type AnimationSpeedMs = 350 | 120 | 0;

export type CardFieldKey =
  | 'owner'
  | 'score'
  | 'resolution'
  | 'rating'
  | 'fileSize'
  | 'createdAt'
  | 'tags'
  | 'custom';

export interface CardFieldConfig {
  id: string;
  key: CardFieldKey;
  label: string;
  isEnabled: boolean;
  customValue: string;
}

export interface MediaPost {
  id: number;
  title: string;
  owner: string;
  tags: string;
  previewUrl: string;
  rating: string;
  width: number;
  height: number;
  score: number;
  isVideo: boolean;
  isLiked: boolean;
  isDownloaded: boolean;
  statusText: string;
  createdAtText: string;
  fileSizeMb: number;
  localPath: string;
}

export interface ThemePalette {
  id: ThemeId;
  name: string;
  subtitle: string;
  swatches: [string, string, string];
  vars: Record<string, string>;
}

export interface WpfFileEntry {
  path: string;
  size: number;
  lines: number;
  category: string;
  language: string;
}

export interface WpfAuditSummary {
  totalFiles: number;
  xmlCount: number;
  oldNamespaceCount: number;
  placeholderCount: number;
  xClassMismatches: number;
  csharp73Issues: number;
  clean: boolean;
}
