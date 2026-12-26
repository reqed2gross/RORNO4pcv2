import { useCallback, useEffect, useMemo, useRef, useState } from 'react';
import {
  Bookmark,
  Eye,
  EyeOff,
  FolderOpen,
  Heart,
  Home,
  Keyboard,
  LayoutGrid,
  List,
  Minus,
  Palette,
  Pause,
  Play,
  Plus,
  Search,
  Settings,
  Square,
  Trash2,
  X,
} from 'lucide-react';
import type {
  AnimationSpeedMs,
  AppTabId,
  CardFieldConfig,
  HomeViewMode,
  MediaPost,
  MediaTypeFilter,
  ThemeId,
} from '../types/rorno';
import { AVAILABLE_FONTS, RORNO_THEMES } from '../utils/rornoThemes';
import {
  DEFAULT_SEARCH_HISTORY,
  HOME_VIEW_MODE_OPTIONS,
  addSearchHistoryItem,
  computeNextGridIndex,
  computeStatusText,
  filterPostsByQuery,
  getAdjacentViewerIndex,
  getFeedContainerClass,
  getGridColumnsForViewMode,
  normalizeSmartQuery,
  removeSearchHistoryItem,
} from '../utils/rornoLogic';
import { MediaCard } from './MediaCard';
import { MediaViewerModal } from './MediaViewerModal';
import { SmartSearchInput } from './SmartSearchInput';

interface DesktopSimulatorProps {
  activeTab: AppTabId;
  onTabChange: (tab: AppTabId) => void;
  themeId: ThemeId;
  onThemeChange: (id: ThemeId) => void;
  appFont: string;
  onFontChange: (css: string) => void;
  cornerRadius: number;
  onCornerRadiusChange: (r: number) => void;
  performanceMode: boolean;
  onPerformanceModeChange: (v: boolean) => void;
  animationSpeed: AnimationSpeedMs;
  onAnimationSpeedChange: (ms: AnimationSpeedMs) => void;
  blurEnabled: boolean;
  onBlurEnabledChange: (v: boolean) => void;
  blurPhotos: boolean;
  onBlurPhotosChange: (v: boolean) => void;
  blurVideos: boolean;
  onBlurVideosChange: (v: boolean) => void;
  blurStrength: number;
  onBlurStrengthChange: (strength: number) => void;
  cardFields: CardFieldConfig[];
  onCardFieldsChange: (next: CardFieldConfig[]) => void;
  homeViewMode: HomeViewMode;
  onHomeViewModeChange: (mode: HomeViewMode) => void;
  posts: MediaPost[];
  onPostsChange: (next: MediaPost[]) => void;
  onLockSession: () => void;
}

const HOTKEY_GUIDE: Array<{ key: string; desc: string }> = [
  { key: '1 – 5', desc: 'Переключение разделов (Главная, Лайки, Скачанные, Настройки, Темы)' },
  { key: '← ↑ ↓ →', desc: 'Навигация по карточкам (и переключение в полном экране)' },
  { key: 'Enter', desc: 'Запустить поиск (в поле Tags) или открыть выбранную карточку' },
  { key: 'L', desc: 'Поставить / убрать лайк у выбранной карточки' },
  { key: 'D', desc: 'Скачать выбранную карточку' },
  { key: 'B', desc: 'Мгновенно включить или выключить блюр (0–100)' },
  { key: 'S', desc: 'Старт / Стоп загрузки на Главном экране' },
  { key: '/', desc: 'Перейти к поиску или полю Tags' },
  { key: 'Esc', desc: 'Закрыть полный экран, справку или снять фокус' },
  { key: 'F1 / ?', desc: 'Открыть или закрыть окно горячих клавиш' },
];

export function DesktopSimulator({
  activeTab,
  onTabChange,
  themeId,
  onThemeChange,
  appFont,
  onFontChange,
  cornerRadius,
  onCornerRadiusChange,
  performanceMode,
  onPerformanceModeChange,
  animationSpeed,
  onAnimationSpeedChange,
  blurEnabled,
  onBlurEnabledChange,
  blurPhotos,
  onBlurPhotosChange,
  blurVideos,
  onBlurVideosChange,
  blurStrength,
  onBlurStrengthChange,
  cardFields,
  onCardFieldsChange,
  homeViewMode,
  onHomeViewModeChange,
  posts,
  onPostsChange,
  onLockSession,
}: DesktopSimulatorProps) {
  const [userId, setUserId] = useState('48201');
  const [apiKey, setApiKey] = useState('dpapi-demo-key-9x');
  const [tags, setTags] = useState('');
  const [searchHistory, setSearchHistory] = useState<string[]>(() => {
    try {
      const saved = window.localStorage.getItem('rorno_search_history');
      if (saved === null) return DEFAULT_SEARCH_HISTORY;
      const parsed: unknown = JSON.parse(saved);
      return Array.isArray(parsed) && parsed.every((item) => typeof item === 'string')
        ? parsed
        : [];
    } catch {
      return DEFAULT_SEARCH_HISTORY;
    }
  });
  const [limit, setLimit] = useState('24');
  const [pages, setPages] = useState('1');
  const [skipHistory, setSkipHistory] = useState(true);
  const [isLoading, setIsLoading] = useState(false);
  const [progress, setProgress] = useState(100);
  const [statusMessage, setStatusMessage] = useState('Готов к загрузке');
  const [credNotice, setCredNotice] = useState('');
  const timerRef = useRef<number | null>(null);
  const toastTimerRef = useRef<number | null>(null);

  const tagsInputRef = useRef<HTMLInputElement | null>(null);
  const likedSearchRef = useRef<HTMLInputElement | null>(null);
  const savedSearchRef = useRef<HTMLInputElement | null>(null);

  const [likedSearch, setLikedSearch] = useState('');
  const [likedFilter, setLikedFilter] = useState<MediaTypeFilter>('all');
  const [downloadFolder, setDownloadFolder] = useState('C:\\Users\\Demo\\Pictures\\Rorno');
  const [savedSearch, setSavedSearch] = useState('');
  const [selectedVideo, setSelectedVideo] = useState<MediaPost | null>(null);
  const [isVideoPlaying, setIsVideoPlaying] = useState(false);

  const [newFieldLabel, setNewFieldLabel] = useState('');
  const [newFieldValue, setNewFieldValue] = useState('');
  const [settingsNotice, setSettingsNotice] = useState('');

  const [isMaximized, setIsMaximized] = useState(false);
  const [showHotkeys, setShowHotkeys] = useState(false);
  const [focusedIndex, setFocusedIndex] = useState<number>(0);
  const [viewerIndex, setViewerIndex] = useState<number | null>(null);
  const [toast, setToast] = useState<string>('');

  const showToast = useCallback((message: string) => {
    setToast(message);
    if (toastTimerRef.current !== null) {
      window.clearTimeout(toastTimerRef.current);
    }
    toastTimerRef.current = window.setTimeout(() => {
      setToast('');
      toastTimerRef.current = null;
    }, 1800);
  }, []);

  const likedPosts = useMemo(
    () => filterPostsByQuery(posts.filter((p) => p.isLiked), likedSearch, likedFilter),
    [posts, likedSearch, likedFilter],
  );
  const savedPosts = useMemo(
    () => filterPostsByQuery(posts.filter((p) => p.isDownloaded), savedSearch, 'all', true),
    [posts, savedSearch],
  );
  const homePosts = useMemo(
    () => filterPostsByQuery(posts, tags, 'all'),
    [posts, tags],
  );

  const visibleCards = useMemo(() => {
    if (activeTab === 'TabHome') return homePosts;
    if (activeTab === 'TabLiked') return likedPosts;
    if (activeTab === 'TabSaved') return savedPosts;
    return [];
  }, [activeTab, homePosts, likedPosts, savedPosts]);

  useEffect(() => {
    if (focusedIndex >= visibleCards.length) {
      setFocusedIndex(Math.max(0, visibleCards.length - 1));
    }
    if (viewerIndex !== null && viewerIndex >= visibleCards.length) {
      setViewerIndex(visibleCards.length > 0 ? visibleCards.length - 1 : null);
    }
  }, [visibleCards.length, focusedIndex, viewerIndex]);

  useEffect(() => {
    setViewerIndex(null);
  }, [activeTab]);

  useEffect(() => {
    try {
      window.localStorage.setItem('rorno_search_history', JSON.stringify(searchHistory));
    } catch {
      // Ignore storage quota errors
    }
  }, [searchHistory]);

  const likedCount = posts.filter((p) => p.isLiked).length;
  const savedCount = posts.filter((p) => p.isDownloaded).length;

  const handleToggleLike = useCallback(
    (id: number) => {
      onPostsChange(
        posts.map((p) => {
          if (p.id !== id) return p;
          const nextLiked = !p.isLiked;
          return {
            ...p,
            isLiked: nextLiked,
            statusText: computeStatusText({ isLiked: nextLiked, isDownloaded: p.isDownloaded }),
          };
        }),
      );
    },
    [posts, onPostsChange],
  );

  const handleDownload = useCallback(
    (id: number) => {
      onPostsChange(
        posts.map((p) => {
          if (p.id !== id) return p;
          return {
            ...p,
            isDownloaded: true,
            localPath: `${downloadFolder}\\rorno_${p.id}.${p.isVideo ? 'mp4' : 'jpg'}`,
            statusText: computeStatusText({ isLiked: p.isLiked, isDownloaded: true }),
          };
        }),
      );
      setStatusMessage(`Сохранено: #${id}`);
      showToast(`Сохранено #${id}`);
    },
    [posts, onPostsChange, downloadFolder, showToast],
  );

  const handleSaveCreds = () => {
    setCredNotice('Ключ сохранён (DPAPI)');
    setStatusMessage('Учётные данные API защищены через DPAPI и сохранены.');
  };

  const handleSearchSubmit = useCallback(
    (rawQuery?: string) => {
      const queryValue = rawQuery !== undefined ? rawQuery : tags;
      if (rawQuery !== undefined) {
        setTags(rawQuery);
      }

      const trimmed = queryValue.trim();
      if (trimmed.length > 0) {
        setSearchHistory((prev) => addSearchHistoryItem(prev, trimmed));
      }

      if (timerRef.current !== null) {
        window.clearInterval(timerRef.current);
        timerRef.current = null;
      }

      const matchedCount = filterPostsByQuery(posts, queryValue, 'all').length;
      const normalized = normalizeSmartQuery(trimmed);
      const aliasHint =
        trimmed.length > 0 && normalized !== trimmed.toLowerCase()
          ? ` («${trimmed}» → ${normalized})`
          : '';

      setIsLoading(true);
      setProgress(12);
      setStatusMessage(
        trimmed.length > 0 ? `Поиск: ${trimmed}${aliasHint}...` : 'Загрузка страницы 1...',
      );

      let step = 12;
      timerRef.current = window.setInterval(() => {
        step += 28;
        if (step >= 100) {
          if (timerRef.current !== null) window.clearInterval(timerRef.current);
          timerRef.current = null;
          setProgress(100);
          setIsLoading(false);
          setStatusMessage(
            trimmed.length > 0
              ? `Поиск: ${trimmed}${aliasHint} · записей: ${matchedCount}`
              : `Загружено записей: ${matchedCount}`,
          );
        } else {
          setProgress(step);
        }
      }, 120);
    },
    [posts, tags],
  );

  const handleStart = useCallback(() => {
    if (isLoading) return;
    handleSearchSubmit();
  }, [isLoading, handleSearchSubmit]);

  const handleStop = useCallback(() => {
    if (timerRef.current !== null) {
      window.clearInterval(timerRef.current);
      timerRef.current = null;
    }
    setIsLoading(false);
    setStatusMessage('Остановлено пользователем.');
  }, []);

  // Global keyboard shortcuts handler
  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      const target = e.target as HTMLElement | null;
      const tag = target?.tagName?.toLowerCase();
      const isEditing = tag === 'input' || tag === 'textarea' || tag === 'select' || target?.isContentEditable;

      if (e.key === 'F1') {
        e.preventDefault();
        setShowHotkeys((prev) => !prev);
        return;
      }

      if (e.key === 'Escape') {
        if (viewerIndex !== null) {
          e.preventDefault();
          setViewerIndex(null);
        } else if (showHotkeys) {
          e.preventDefault();
          setShowHotkeys(false);
        } else if (isEditing && target) {
          target.blur();
        }
        return;
      }

      if (isEditing || e.ctrlKey || e.metaKey || e.altKey) {
        return;
      }

      const key = e.key.toLowerCase();

      if (e.key === '?') {
        e.preventDefault();
        setShowHotkeys((prev) => !prev);
        return;
      }

      if (key === '1') {
        onTabChange('TabHome');
        showToast('Главный экран');
        return;
      }
      if (key === '2') {
        onTabChange('TabLiked');
        showToast('Понравившиеся');
        return;
      }
      if (key === '3') {
        onTabChange('TabSaved');
        showToast('Скачанные');
        return;
      }
      if (key === '4') {
        onTabChange('TabSettings');
        showToast('Настройки');
        return;
      }
      if (key === '5') {
        onTabChange('TabPersonalize');
        showToast('Персонализация');
        return;
      }

      if (key === 'b' || key === 'и') {
        e.preventDefault();
        const next = !blurEnabled;
        onBlurEnabledChange(next);
        showToast(next ? `Блюр включён (${blurStrength}/100)` : 'Блюр выключен');
        return;
      }

      if (key === 's' || key === 'ы') {
        if (activeTab === 'TabHome') {
          e.preventDefault();
          if (isLoading) {
            handleStop();
            showToast('Загрузка остановлена');
          } else {
            handleStart();
            showToast('Загрузка запущена');
          }
        }
        return;
      }

      if (e.key === '/') {
        e.preventDefault();
        if (activeTab === 'TabHome') tagsInputRef.current?.focus();
        else if (activeTab === 'TabLiked') likedSearchRef.current?.focus();
        else if (activeTab === 'TabSaved') savedSearchRef.current?.focus();
        return;
      }

      if (viewerIndex !== null && visibleCards.length > 0) {
        if (e.key === 'ArrowRight') {
          e.preventDefault();
          const next = getAdjacentViewerIndex(viewerIndex, visibleCards.length, 1);
          setViewerIndex(next);
          setFocusedIndex(next);
          return;
        }
        if (e.key === 'ArrowLeft') {
          e.preventDefault();
          const next = getAdjacentViewerIndex(viewerIndex, visibleCards.length, -1);
          setViewerIndex(next);
          setFocusedIndex(next);
          return;
        }
        const activePost = visibleCards[viewerIndex];
        if (activePost) {
          if (key === 'l' || key === 'д') {
            e.preventDefault();
            handleToggleLike(activePost.id);
            showToast(activePost.isLiked ? `Убран лайк #${activePost.id}` : `В избранном #${activePost.id}`);
            return;
          }
          if (key === 'd' || key === 'в') {
            e.preventDefault();
            handleDownload(activePost.id);
            return;
          }
        }
        return;
      }

      if (visibleCards.length > 0) {
        const cols = getGridColumnsForViewMode(homeViewMode, window.innerWidth);
        if (e.key === 'ArrowRight') {
          e.preventDefault();
          setFocusedIndex((idx) => computeNextGridIndex(idx, visibleCards.length, cols, 'right'));
          return;
        }
        if (e.key === 'ArrowLeft') {
          e.preventDefault();
          setFocusedIndex((idx) => computeNextGridIndex(idx, visibleCards.length, cols, 'left'));
          return;
        }
        if (e.key === 'ArrowDown') {
          e.preventDefault();
          setFocusedIndex((idx) => computeNextGridIndex(idx, visibleCards.length, cols, 'down'));
          return;
        }
        if (e.key === 'ArrowUp') {
          e.preventDefault();
          setFocusedIndex((idx) => computeNextGridIndex(idx, visibleCards.length, cols, 'up'));
          return;
        }

        const currentCard = visibleCards[focusedIndex];
        if (!currentCard) return;

        if (e.key === 'Enter' && target === document.body) {
          e.preventDefault();
          setViewerIndex(focusedIndex);
          return;
        }

        if (key === 'l' || key === 'д') {
          e.preventDefault();
          handleToggleLike(currentCard.id);
          showToast(currentCard.isLiked ? `Убран лайк #${currentCard.id}` : `В избранном #${currentCard.id}`);
          return;
        }
        if (key === 'd' || key === 'в') {
          e.preventDefault();
          handleDownload(currentCard.id);
          return;
        }
      }
    };

    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, [
    activeTab,
    blurEnabled,
    blurStrength,
    focusedIndex,
    handleDownload,
    handleStart,
    handleStop,
    handleToggleLike,
    homeViewMode,
    isLoading,
    onBlurEnabledChange,
    onTabChange,
    showHotkeys,
    showToast,
    viewerIndex,
    visibleCards,
  ]);

  const handleAddField = () => {
    const label = newFieldLabel.trim();
    if (!label) {
      setSettingsNotice('Введите название поля.');
      return;
    }
    const next: CardFieldConfig = {
      id: `f-${Date.now()}`,
      key: 'custom',
      label,
      isEnabled: true,
      customValue: newFieldValue.trim() || '—',
    };
    onCardFieldsChange([...cardFields, next]);
    setNewFieldLabel('');
    setNewFieldValue('');
    setSettingsNotice(`Поле добавлено: ${label}`);
  };

  const handlePickFolder = () => {
    const presets = [
      'C:\\Users\\Demo\\Pictures\\Rorno',
      'D:\\MediaArchive\\Rorno',
      'C:\\Users\\Demo\\Downloads\\RornoCollection',
    ];
    const currentIndex = presets.indexOf(downloadFolder);
    setDownloadFolder(presets[(currentIndex + 1) % presets.length]);
  };

  const topNavItems: Array<{ id: AppTabId; label: string; count: number; hint: string; icon: typeof Home }> = [
    { id: 'TabHome', label: 'Главный экран', count: homePosts.length, hint: '1', icon: Home },
    { id: 'TabLiked', label: 'Понравившиеся', count: likedCount, hint: '2', icon: Heart },
    { id: 'TabSaved', label: 'Скачанные', count: savedCount, hint: '3', icon: Bookmark },
  ];

  const bottomNavItems: Array<{ id: AppTabId; label: string; hint: string; icon: typeof Settings }> = [
    { id: 'TabSettings', label: 'Настройки', hint: '4', icon: Settings },
    { id: 'TabPersonalize', label: 'Персонализация', hint: '5', icon: Palette },
  ];

  return (
    <div className="mx-auto flex w-full flex-1 flex-col px-3 py-3 md:px-5 md:py-4">
      <div
        className={`relative mx-auto flex w-full flex-col overflow-hidden border transition-all md:h-[calc(100vh-88px)] md:min-h-[620px] ${
          isMaximized ? 'max-w-none' : 'max-w-[1380px]'
        }`}
        style={{
          background: 'var(--r-window)',
          borderColor: 'var(--r-border)',
          borderRadius: isMaximized ? '0px' : 'var(--r-radius)',
          boxShadow: performanceMode ? 'none' : 'var(--r-shadow)',
          fontFamily: appFont,
        }}
        data-testid="rorno-main-window"
      >
        {/* Custom 40px Title Bar */}
        <div
          className="flex h-10 shrink-0 items-center justify-between border-b pl-3.5"
          style={{
            background: 'var(--r-sidebar)',
            borderColor: 'var(--r-border)',
          }}
        >
          <div className="flex items-center gap-2.5">
            <img
              src="/assets/aistudio/Rorno_deaa450a.png"
              alt="Rorno"
              className="h-5 w-5 rounded object-contain"
            />
            <span className="text-[12.5px] font-bold tracking-tight" style={{ color: 'var(--r-text)' }}>
              RORNO
            </span>
            <span className="text-[12px]" style={{ color: 'var(--r-text-secondary)' }}>
              Медиа-библиотека
            </span>
          </div>

          <div className="flex items-center">
            <button
              type="button"
              onClick={() => {
                const next = !blurEnabled;
                onBlurEnabledChange(next);
                showToast(next ? `Блюр включён (${blurStrength}/100)` : 'Блюр выключен');
              }}
              aria-label={blurEnabled ? 'Выключить блюр (B)' : 'Включить блюр (B)'}
              title={blurEnabled ? 'Блюр вкл — нажми B чтобы выключить' : 'Блюр выкл — нажми B чтобы включить'}
              className="flex h-10 w-10 cursor-pointer items-center justify-center transition-colors hover:bg-[var(--r-hover)]"
              style={{ color: blurEnabled ? 'var(--r-accent)' : 'var(--r-text-muted)' }}
            >
              {blurEnabled ? <EyeOff className="h-3.5 w-3.5" /> : <Eye className="h-3.5 w-3.5" />}
            </button>
            <button
              type="button"
              onClick={() => setIsMaximized(false)}
              aria-label="Свернуть окно"
              className="flex h-10 w-10 cursor-pointer items-center justify-center transition-colors hover:bg-[var(--r-hover)]"
              style={{ color: 'var(--r-text-secondary)' }}
            >
              <Minus className="h-3.5 w-3.5" />
            </button>
            <button
              type="button"
              onClick={() => setIsMaximized((prev) => !prev)}
              aria-label={isMaximized ? 'Восстановить окно' : 'Развернуть окно'}
              className="flex h-10 w-10 cursor-pointer items-center justify-center transition-colors hover:bg-[var(--r-hover)]"
              style={{ color: 'var(--r-text-secondary)' }}
            >
              <Square className="h-3 w-3" />
            </button>
            <button
              type="button"
              onClick={onLockSession}
              aria-label="Открыть окно приветствия и входа"
              title="Выйти к окну приветствия"
              className="flex h-10 w-10 cursor-pointer items-center justify-center transition-colors hover:bg-[#E11D48] hover:text-white"
              style={{ color: 'var(--r-text-secondary)' }}
            >
              <X className="h-3.5 w-3.5" />
            </button>
          </div>
        </div>

        {/* Body: 228px Sidebar + Content */}
        <div className="flex min-h-0 flex-1 flex-col md:flex-row">
          {/* Left Sidebar (228px on desktop) */}
          <nav
            aria-label="Разделы Rorno"
            className="flex w-full shrink-0 flex-row justify-between gap-2 overflow-x-auto border-b p-2.5 md:w-[228px] md:flex-col md:overflow-visible md:border-r md:border-b-0 md:p-3"
            style={{
              background: 'var(--r-sidebar)',
              borderColor: 'var(--r-border)',
            }}
          >
            <div className="flex flex-row gap-1 md:flex-col">
              {topNavItems.map((item) => {
                const Icon = item.icon;
                const active = activeTab === item.id;
                return (
                  <button
                    key={item.id}
                    type="button"
                    onClick={() => onTabChange(item.id)}
                    aria-current={active ? 'page' : undefined}
                    className="relative flex cursor-pointer items-center justify-between gap-2 px-3 py-2.5 text-[13px] font-medium whitespace-nowrap transition-all active:scale-[0.985]"
                    style={{
                      borderRadius: 'var(--r-radius-inner)',
                      background: active ? 'var(--r-nav-active)' : 'transparent',
                      color: active ? 'var(--r-text)' : 'var(--r-text-secondary)',
                    }}
                  >
                    <span className="flex items-center gap-2.5">
                      <Icon className="h-4 w-4 shrink-0" style={active ? { color: 'var(--r-accent)' } : undefined} />
                      <span>{item.label}</span>
                    </span>
                    <span
                      className="font-mono-tabular text-[11.5px]"
                      style={{ color: active ? 'var(--r-text)' : 'var(--r-text-muted)' }}
                      data-testid={`counter-${item.id}`}
                    >
                      {item.count}
                    </span>
                  </button>
                );
              })}
            </div>

            <div className="flex flex-row gap-1 md:mt-auto md:flex-col md:border-t md:pt-2.5" style={{ borderColor: 'var(--r-border)' }}>
              {bottomNavItems.map((item) => {
                const Icon = item.icon;
                const active = activeTab === item.id;
                return (
                  <button
                    key={item.id}
                    type="button"
                    onClick={() => onTabChange(item.id)}
                    aria-current={active ? 'page' : undefined}
                    className="relative flex cursor-pointer items-center justify-between gap-2 px-3 py-2.5 text-[13px] font-medium whitespace-nowrap transition-all active:scale-[0.985]"
                    style={{
                      borderRadius: 'var(--r-radius-inner)',
                      background: active ? 'var(--r-nav-active)' : 'transparent',
                      color: active ? 'var(--r-text)' : 'var(--r-text-secondary)',
                    }}
                  >
                    <span className="flex items-center gap-2.5">
                      <Icon className="h-4 w-4 shrink-0" style={active ? { color: 'var(--r-accent)' } : undefined} />
                      <span>{item.label}</span>
                    </span>
                    <span className="font-mono-tabular hidden text-[10px] md:inline" style={{ color: 'var(--r-text-muted)' }}>
                      {item.hint}
                    </span>
                  </button>
                );
              })}
              <button
                type="button"
                onClick={() => setShowHotkeys(true)}
                className="flex cursor-pointer items-center justify-between gap-2 px-3 py-2 text-[12px] whitespace-nowrap transition-colors hover:bg-[var(--r-hover)]"
                style={{
                  borderRadius: 'var(--r-radius-inner)',
                  color: 'var(--r-text-muted)',
                }}
              >
                <span className="flex items-center gap-2.5">
                  <Keyboard className="h-3.5 w-3.5 shrink-0" />
                  <span>Клавиши</span>
                </span>
                <span className="font-mono-tabular text-[10px]">F1</span>
              </button>
            </div>
          </nav>

          {/* Main View Host */}
          <main className="rorno-scroll min-w-0 flex-1 overflow-y-auto p-4 md:p-5">
            <div key={activeTab} className="rorno-view-enter">
              {activeTab === 'TabHome' && (
                <div className="space-y-3" data-testid="tab-home">
                  {/* 2-row Toolbar with 10.5px uppercase labels strictly above inputs */}
                  <div
                    className="space-y-3 border p-3.5"
                    style={{
                      background: 'var(--r-surface)',
                      borderColor: 'var(--r-border)',
                      borderRadius: 'var(--r-radius)',
                    }}
                  >
                    <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-[160px_1fr_auto]">
                      <div>
                        <label htmlFor="user-id" className="mb-1 block text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                          User ID
                        </label>
                        <input
                          id="user-id"
                          type="text"
                          value={userId}
                          onChange={(e) => setUserId(e.target.value)}
                          className="font-mono-tabular h-[34px] w-full border px-2.5 text-[12.5px] outline-none transition-colors focus:border-[var(--r-accent)]"
                          style={{
                            background: 'var(--r-input)',
                            borderColor: 'var(--r-border)',
                            color: 'var(--r-text)',
                            borderRadius: 'var(--r-radius-inner)',
                          }}
                        />
                      </div>
                      <div>
                        <label htmlFor="api-key" className="mb-1 block text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                          API Key (DPAPI)
                        </label>
                        <input
                          id="api-key"
                          type="password"
                          value={apiKey}
                          onChange={(e) => setApiKey(e.target.value)}
                          className="font-mono-tabular h-[34px] w-full border px-2.5 text-[12.5px] outline-none transition-colors focus:border-[var(--r-accent)]"
                          style={{
                            background: 'var(--r-input)',
                            borderColor: 'var(--r-border)',
                            color: 'var(--r-text)',
                            borderRadius: 'var(--r-radius-inner)',
                          }}
                        />
                      </div>
                      <div className="flex items-end">
                        <button
                          type="button"
                          onClick={handleSaveCreds}
                          className="h-[34px] cursor-pointer border px-3.5 text-[12.5px] font-semibold whitespace-nowrap transition-all active:scale-[0.98]"
                          style={{
                            background: 'var(--r-elevated)',
                            borderColor: 'var(--r-border)',
                            color: 'var(--r-text)',
                            borderRadius: 'var(--r-radius-inner)',
                          }}
                        >
                          Сохранить ключ
                        </button>
                      </div>
                    </div>

                    <div className="grid grid-cols-1 gap-2.5 lg:grid-cols-[1fr_76px_76px_auto_auto]">
                      <SmartSearchInput
                        ref={tagsInputRef}
                        id="tags-input"
                        label="Tags (нажмите / · Enter — поиск)"
                        value={tags}
                        onChange={setTags}
                        onSubmit={handleSearchSubmit}
                        history={searchHistory}
                        onRemoveHistoryItem={(item) =>
                          setSearchHistory((prev) => removeSearchHistoryItem(prev, item))
                        }
                        onClearHistory={() => {
                          setSearchHistory([]);
                          showToast('История поиска очищена');
                        }}
                      />
                      <div>
                        <label htmlFor="limit-input" className="mb-1 block text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                          Limit
                        </label>
                        <input
                          id="limit-input"
                          type="number"
                          min={1}
                          max={100}
                          value={limit}
                          onChange={(e) => setLimit(e.target.value)}
                          className="font-mono-tabular h-[34px] w-full border px-2.5 text-[12.5px] outline-none transition-colors focus:border-[var(--r-accent)]"
                          style={{
                            background: 'var(--r-input)',
                            borderColor: 'var(--r-border)',
                            color: 'var(--r-text)',
                            borderRadius: 'var(--r-radius-inner)',
                          }}
                        />
                      </div>
                      <div>
                        <label htmlFor="pages-input" className="mb-1 block text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                          Pages
                        </label>
                        <input
                          id="pages-input"
                          type="number"
                          min={1}
                          max={20}
                          value={pages}
                          onChange={(e) => setPages(e.target.value)}
                          className="font-mono-tabular h-[34px] w-full border px-2.5 text-[12.5px] outline-none transition-colors focus:border-[var(--r-accent)]"
                          style={{
                            background: 'var(--r-input)',
                            borderColor: 'var(--r-border)',
                            color: 'var(--r-text)',
                            borderRadius: 'var(--r-radius-inner)',
                          }}
                        />
                      </div>
                      <label className="flex h-[34px] cursor-pointer items-center gap-2 self-end text-[12.5px] whitespace-nowrap select-none" style={{ color: 'var(--r-text-secondary)' }}>
                        <input
                          type="checkbox"
                          checked={skipHistory}
                          onChange={(e) => setSkipHistory(e.target.checked)}
                          className="h-4 w-4 accent-[var(--r-accent)]"
                        />
                        <span>Пропускать историю</span>
                      </label>
                      <div className="flex items-end gap-2">
                        <button
                          type="button"
                          onClick={handleStart}
                          disabled={isLoading}
                          className="h-[34px] cursor-pointer px-4.5 text-[12.5px] font-semibold whitespace-nowrap transition-all active:scale-[0.98] disabled:opacity-50"
                          style={{
                            background: 'var(--r-accent)',
                            color: 'var(--r-accent-text)',
                            borderRadius: 'var(--r-radius-inner)',
                          }}
                        >
                          Старт
                        </button>
                        <button
                          type="button"
                          onClick={handleStop}
                          disabled={!isLoading}
                          className="h-[34px] cursor-pointer border px-4 text-[12.5px] font-semibold whitespace-nowrap transition-all active:scale-[0.98] disabled:opacity-45"
                          style={{
                            background: 'var(--r-elevated)',
                            borderColor: 'var(--r-border)',
                            color: 'var(--r-text)',
                            borderRadius: 'var(--r-radius-inner)',
                          }}
                        >
                          Стоп
                        </button>
                      </div>
                    </div>
                  </div>

                  {/* 4px ProgressBar */}
                  <div className="h-1 w-full overflow-hidden rounded-full" style={{ background: 'var(--r-border)' }}>
                    <div
                      className="h-full transition-all"
                      style={{
                        width: `${progress}%`,
                        background: 'var(--r-accent)',
                        transitionDuration: performanceMode ? '0ms' : '180ms',
                      }}
                    />
                  </div>

                  <div className="flex flex-wrap items-center justify-between gap-2 text-xs">
                    <span style={{ color: 'var(--r-text-secondary)' }}>{statusMessage}</span>
                    {credNotice && <span style={{ color: 'var(--r-success)' }}>{credNotice}</span>}
                  </div>

                  {/* Card Grid / Tiles / Compact / List */}
                  <div
                    className={getFeedContainerClass(homeViewMode)}
                    data-testid="home-feed-container"
                    data-view-mode={homeViewMode}
                  >
                    {homePosts.map((post, idx) => (
                      <MediaCard
                        key={post.id}
                        post={post}
                        index={idx}
                        viewMode={homeViewMode}
                        cardFields={cardFields}
                        blurEnabled={blurEnabled}
                        blurPhotos={blurPhotos}
                        blurVideos={blurVideos}
                        blurStrength={blurStrength}
                        animationSpeed={animationSpeed}
                        performanceMode={performanceMode}
                        isKeyboardFocused={focusedIndex === idx}
                        onToggleLike={handleToggleLike}
                        onDownload={handleDownload}
                        onSelect={() => {
                          setFocusedIndex(idx);
                          setViewerIndex(idx);
                        }}
                      />
                    ))}
                  </div>
                  {homePosts.length === 0 && (
                    <div className="border p-8 text-center text-sm" style={{ background: 'var(--r-surface)', borderColor: 'var(--r-border)', color: 'var(--r-text-muted)', borderRadius: 'var(--r-radius)' }}>
                      По текущему фильтру записей не найдено.
                    </div>
                  )}
                </div>
              )}

              {activeTab === 'TabLiked' && (
                <div className="space-y-4" data-testid="tab-liked">
                  <div
                    className="flex flex-col gap-3 border p-3.5 sm:flex-row sm:items-end"
                    style={{
                      background: 'var(--r-surface)',
                      borderColor: 'var(--r-border)',
                      borderRadius: 'var(--r-radius)',
                    }}
                  >
                    <div className="flex-1">
                      <label htmlFor="liked-search" className="mb-1 block text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                        Поиск по тегам / ID / автору (/)
                      </label>
                      <div className="relative">
                        <Search className="pointer-events-none absolute top-1/2 left-2.5 h-3.5 w-3.5 -translate-y-1/2" style={{ color: 'var(--r-text-muted)' }} />
                        <input
                          ref={likedSearchRef}
                          id="liked-search"
                          type="text"
                          value={likedSearch}
                          onChange={(e) => setLikedSearch(e.target.value)}
                          placeholder="Введите тег, ID или автора..."
                          className="h-[34px] w-full border pr-2.5 pl-8 text-[12.5px] outline-none transition-colors focus:border-[var(--r-accent)]"
                          style={{
                            background: 'var(--r-input)',
                            borderColor: 'var(--r-border)',
                            color: 'var(--r-text)',
                            borderRadius: 'var(--r-radius-inner)',
                          }}
                        />
                      </div>
                    </div>

                    {/* Segmented control: Все | Photo | Video */}
                    <div
                      className="inline-flex shrink-0 border p-1"
                      style={{
                        background: 'var(--r-input)',
                        borderColor: 'var(--r-border)',
                        borderRadius: 'var(--r-radius-inner)',
                      }}
                      role="group"
                      aria-label="Фильтр типа медиа"
                    >
                      {(
                        [
                          { id: 'all', label: 'Все' },
                          { id: 'photo', label: 'Photo' },
                          { id: 'video', label: 'Video' },
                        ] as const
                      ).map((opt) => {
                        const active = likedFilter === opt.id;
                        return (
                          <button
                            key={opt.id}
                            type="button"
                            onClick={() => setLikedFilter(opt.id)}
                            aria-pressed={active}
                            className="cursor-pointer px-3.5 py-1.5 text-xs font-medium whitespace-nowrap transition-colors"
                            style={{
                              borderRadius: '5px',
                              background: active ? 'var(--r-accent)' : 'transparent',
                              color: active ? 'var(--r-accent-text)' : 'var(--r-text-secondary)',
                            }}
                          >
                            {opt.label}
                          </button>
                        );
                      })}
                    </div>
                  </div>

                  <div className={getFeedContainerClass(homeViewMode)} data-view-mode={homeViewMode}>
                    {likedPosts.map((post, idx) => (
                      <MediaCard
                        key={post.id}
                        post={post}
                        index={idx}
                        viewMode={homeViewMode}
                        cardFields={cardFields}
                        blurEnabled={blurEnabled}
                        blurPhotos={blurPhotos}
                        blurVideos={blurVideos}
                        blurStrength={blurStrength}
                        animationSpeed={animationSpeed}
                        performanceMode={performanceMode}
                        isKeyboardFocused={focusedIndex === idx}
                        onToggleLike={handleToggleLike}
                        onDownload={handleDownload}
                        onSelect={() => {
                          setFocusedIndex(idx);
                          setViewerIndex(idx);
                        }}
                      />
                    ))}
                  </div>
                  {likedPosts.length === 0 && (
                    <div className="border p-8 text-center text-sm" style={{ background: 'var(--r-surface)', borderColor: 'var(--r-border)', color: 'var(--r-text-muted)', borderRadius: 'var(--r-radius)' }}>
                      Нет понравившихся записей по выбранному фильтру.
                    </div>
                  )}
                </div>
              )}

              {activeTab === 'TabSaved' && (
                <div className="space-y-4" data-testid="tab-saved">
                  <div
                    className="grid grid-cols-1 gap-2.5 border p-3.5 lg:grid-cols-[1.2fr_auto_1fr]"
                    style={{
                      background: 'var(--r-surface)',
                      borderColor: 'var(--r-border)',
                      borderRadius: 'var(--r-radius)',
                    }}
                  >
                    <div>
                      <label htmlFor="folder-path" className="mb-1 block text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                        Папка сохранения
                      </label>
                      <input
                        id="folder-path"
                        type="text"
                        value={downloadFolder}
                        onChange={(e) => setDownloadFolder(e.target.value)}
                        className="font-mono-tabular h-[34px] w-full border px-2.5 text-[12.5px] outline-none transition-colors focus:border-[var(--r-accent)]"
                        style={{
                          background: 'var(--r-input)',
                          borderColor: 'var(--r-border)',
                          color: 'var(--r-text)',
                          borderRadius: 'var(--r-radius-inner)',
                        }}
                      />
                    </div>
                    <div className="flex items-end">
                      <button
                        type="button"
                        onClick={handlePickFolder}
                        className="inline-flex h-[34px] cursor-pointer items-center gap-1.5 border px-3.5 text-[12.5px] font-semibold whitespace-nowrap transition-all active:scale-[0.98]"
                        style={{
                          background: 'var(--r-elevated)',
                          borderColor: 'var(--r-border)',
                          color: 'var(--r-text)',
                          borderRadius: 'var(--r-radius-inner)',
                        }}
                      >
                        <FolderOpen className="h-3.5 w-3.5" />
                        <span>Выбрать папку</span>
                      </button>
                    </div>
                    <div>
                      <label htmlFor="saved-search" className="mb-1 block text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                        Локальный поиск (/)
                      </label>
                      <input
                        ref={savedSearchRef}
                        id="saved-search"
                        type="text"
                        value={savedSearch}
                        onChange={(e) => setSavedSearch(e.target.value)}
                        placeholder="Поиск по имени файла, ID или тегу..."
                        className="h-[34px] w-full border px-2.5 text-[12.5px] outline-none transition-colors focus:border-[var(--r-accent)]"
                        style={{
                          background: 'var(--r-input)',
                          borderColor: 'var(--r-border)',
                          color: 'var(--r-text)',
                          borderRadius: 'var(--r-radius-inner)',
                        }}
                      />
                    </div>
                  </div>

                  <div className={getFeedContainerClass(homeViewMode)} data-view-mode={homeViewMode}>
                    {savedPosts.map((post, idx) => (
                      <MediaCard
                        key={post.id}
                        post={post}
                        index={idx}
                        viewMode={homeViewMode}
                        cardFields={cardFields}
                        blurEnabled={blurEnabled}
                        blurPhotos={blurPhotos}
                        blurVideos={blurVideos}
                        blurStrength={blurStrength}
                        animationSpeed={animationSpeed}
                        performanceMode={performanceMode}
                        isKeyboardFocused={focusedIndex === idx}
                        onToggleLike={handleToggleLike}
                        onDownload={handleDownload}
                        onSelect={(p) => {
                          setFocusedIndex(idx);
                          setSelectedVideo(p);
                          setIsVideoPlaying(true);
                          setViewerIndex(idx);
                        }}
                      />
                    ))}
                  </div>

                  {/* YouTubePlayerControl preview */}
                  <div
                    className="flex flex-wrap items-center justify-between gap-3 border px-4 py-3"
                    style={{
                      background: 'var(--r-surface)',
                      borderColor: 'var(--r-border)',
                      borderRadius: 'var(--r-radius)',
                    }}
                  >
                    <div className="flex items-center gap-3">
                      <button
                        type="button"
                        onClick={() => setIsVideoPlaying((prev) => !prev)}
                        aria-label={isVideoPlaying ? 'Пауза' : 'Играть'}
                        className="flex h-9 w-9 cursor-pointer items-center justify-center rounded-full transition-transform active:scale-95"
                        style={{ background: 'var(--r-accent)', color: 'var(--r-accent-text)' }}
                      >
                        {isVideoPlaying ? <Pause className="h-4 w-4" /> : <Play className="h-4 w-4 fill-current" />}
                      </button>
                      <div>
                        <div className="text-[13px] font-semibold" style={{ color: 'var(--r-text)' }}>
                          {selectedVideo ? `#${selectedVideo.id} — ${selectedVideo.title}` : 'Встроенный медиаплеер (YouTubePlayerControl)'}
                        </div>
                        <div className="text-xs" style={{ color: 'var(--r-text-muted)' }}>
                          {selectedVideo ? selectedVideo.localPath : 'Нажмите на любую карточку выше, чтобы открыть локальный файл.'}
                        </div>
                      </div>
                    </div>
                  </div>
                </div>
              )}

              {activeTab === 'TabSettings' && (
                <div className="max-w-[780px] space-y-4" data-testid="tab-settings">
                  <div>
                    <h2 className="text-[22px] font-bold tracking-tight" style={{ color: 'var(--r-text)' }}>
                      Настройки
                    </h2>
                    <p className="mt-1 text-[13px]" style={{ color: 'var(--r-text-secondary)' }}>
                      Вид главного экрана, анимации, блюр (0–100) и конструктор метаданных.
                    </p>
                  </div>

                  {/* Home View Mode Selector */}
                  <section className="border p-4.5" style={{ background: 'var(--r-surface)', borderColor: 'var(--r-border)', borderRadius: 'var(--r-radius)' }}>
                    <div className="mb-3 flex items-center justify-between gap-2">
                      <span className="text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                        Вид главного экрана
                      </span>
                      <span className="text-[11px]" style={{ color: 'var(--r-text-muted)' }}>
                        {HOME_VIEW_MODE_OPTIONS.find((o) => o.id === homeViewMode)?.label}
                      </span>
                    </div>
                    <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2" role="group" aria-label="Вид главного экрана">
                      {HOME_VIEW_MODE_OPTIONS.map((opt) => {
                        const active = homeViewMode === opt.id;
                        return (
                          <button
                            key={opt.id}
                            type="button"
                            onClick={() => {
                              onHomeViewModeChange(opt.id);
                              showToast(`Вид: ${opt.label}`);
                            }}
                            aria-pressed={active}
                            data-testid={`view-mode-btn-${opt.id}`}
                            className="flex cursor-pointer items-center gap-3.5 border p-3 text-left transition-all active:scale-[0.985]"
                            style={{
                              borderRadius: 'var(--r-radius-inner)',
                              background: active ? 'var(--r-nav-active)' : 'var(--r-elevated)',
                              borderColor: active ? 'var(--r-accent)' : 'var(--r-border)',
                            }}
                          >
                            {/* Mini wireframe preview icon */}
                            <div
                              className="flex h-12 w-16 shrink-0 items-center justify-center rounded border p-1.5"
                              style={{
                                background: 'var(--r-input)',
                                borderColor: active ? 'var(--r-accent)' : 'var(--r-border)',
                              }}
                              aria-hidden="true"
                            >
                              {opt.id === 'grid' && (
                                <LayoutGrid className="h-6 w-6" style={{ color: active ? 'var(--r-accent)' : 'var(--r-text-secondary)' }} />
                              )}
                              {opt.id === 'tiles' && (
                                <div className="grid h-full w-full grid-cols-3 gap-0.5">
                                  {Array.from({ length: 6 }).map((_, i) => (
                                    <span
                                      key={i}
                                      className="rounded-[1px]"
                                      style={{ background: active ? 'var(--r-accent)' : 'var(--r-text-muted)', opacity: active ? 0.85 : 0.6 }}
                                    />
                                  ))}
                                </div>
                              )}
                              {opt.id === 'compact' && (
                                <div className="grid h-full w-full grid-cols-4 gap-0.5">
                                  {Array.from({ length: 8 }).map((_, i) => (
                                    <span
                                      key={i}
                                      className="rounded-[1px]"
                                      style={{ background: active ? 'var(--r-accent)' : 'var(--r-text-muted)', opacity: active ? 0.85 : 0.6 }}
                                    />
                                  ))}
                                </div>
                              )}
                              {opt.id === 'list' && (
                                <List className="h-6 w-6" style={{ color: active ? 'var(--r-accent)' : 'var(--r-text-secondary)' }} />
                              )}
                            </div>

                            <div className="min-w-0">
                              <div className="text-[13.5px] font-semibold" style={{ color: 'var(--r-text)' }}>
                                {opt.label}
                              </div>
                              <div className="mt-0.5 text-[11px] leading-snug" style={{ color: 'var(--r-text-muted)' }}>
                                {opt.description}
                              </div>
                            </div>
                          </button>
                        );
                      })}
                    </div>
                  </section>

                  {/* Animation speed */}
                  <section className="border p-4.5" style={{ background: 'var(--r-surface)', borderColor: 'var(--r-border)', borderRadius: 'var(--r-radius)' }}>
                    <div className="mb-2.5 text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                      Скорость анимаций
                    </div>
                    <div className="flex flex-wrap gap-2">
                      {(
                        [
                          { label: 'Плавнее (350 мс)', value: 350 },
                          { label: 'Резче (120 мс)', value: 120 },
                          { label: 'Без анимаций (0 мс)', value: 0 },
                        ] as const
                      ).map((opt) => {
                        const active = animationSpeed === opt.value;
                        return (
                          <button
                            key={opt.value}
                            type="button"
                            onClick={() => onAnimationSpeedChange(opt.value)}
                            className="cursor-pointer border px-3.5 py-2 text-xs font-medium whitespace-nowrap transition-all active:scale-[0.98]"
                            style={{
                              borderRadius: 'var(--r-radius-inner)',
                              background: active ? 'var(--r-accent)' : 'var(--r-elevated)',
                              borderColor: active ? 'var(--r-accent)' : 'var(--r-border)',
                              color: active ? 'var(--r-accent-text)' : 'var(--r-text)',
                            }}
                          >
                            {opt.label}
                          </button>
                        );
                      })}
                    </div>
                  </section>

                  {/* Blur (Master OFF toggle + 0-100 slider) */}
                  <section className="border p-4.5" style={{ background: 'var(--r-surface)', borderColor: 'var(--r-border)', borderRadius: 'var(--r-radius)' }}>
                    <div className="mb-3 flex items-center justify-between gap-2">
                      <span className="text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                        Блюр медиакарточек
                      </span>
                      <span className="font-mono-tabular text-[11px]" style={{ color: 'var(--r-text-muted)' }}>
                        Клавиша B
                      </span>
                    </div>

                    <div className="space-y-2.5">
                      <label className="flex cursor-pointer items-center gap-2.5 text-[13.5px] font-semibold" style={{ color: 'var(--r-text)' }}>
                        <input
                          type="checkbox"
                          checked={blurEnabled}
                          onChange={(e) => onBlurEnabledChange(e.target.checked)}
                          aria-label="Включить блюр"
                          className="h-4 w-4 accent-[var(--r-accent)]"
                        />
                        <span>Включить блюр</span>
                      </label>
                      <label className={`flex cursor-pointer items-center gap-2.5 text-[13px] ${!blurEnabled ? 'opacity-45' : ''}`} style={{ color: 'var(--r-text-secondary)' }}>
                        <input
                          type="checkbox"
                          checked={blurPhotos}
                          disabled={!blurEnabled}
                          onChange={(e) => onBlurPhotosChange(e.target.checked)}
                          className="h-4 w-4 accent-[var(--r-accent)]"
                        />
                        <span>Размывать фото до наведения</span>
                      </label>
                      <label className={`flex cursor-pointer items-center gap-2.5 text-[13px] ${!blurEnabled ? 'opacity-45' : ''}`} style={{ color: 'var(--r-text-secondary)' }}>
                        <input
                          type="checkbox"
                          checked={blurVideos}
                          disabled={!blurEnabled}
                          onChange={(e) => onBlurVideosChange(e.target.checked)}
                          className="h-4 w-4 accent-[var(--r-accent)]"
                        />
                        <span>Размывать видео до наведения</span>
                      </label>
                    </div>

                    <div className={`mt-4 ${!blurEnabled ? 'opacity-45' : ''}`}>
                      <div className="mb-1.5 flex items-center justify-between text-xs">
                        <span style={{ color: 'var(--r-text-secondary)' }}>Сила блюра (0–100)</span>
                        <span className="font-mono-tabular font-semibold" style={{ color: 'var(--r-text)' }} data-testid="blur-value-label">
                          {blurEnabled ? `${blurStrength} / 100` : 'Выключен'}
                        </span>
                      </div>
                      <input
                        type="range"
                        min={0}
                        max={100}
                        value={blurStrength}
                        disabled={!blurEnabled}
                        onChange={(e) => onBlurStrengthChange(Number(e.target.value))}
                        aria-label="Сила блюра от 0 до 100"
                        className="rorno-slider"
                      />
                    </div>
                  </section>

                  {/* Card Metadata Constructor */}
                  <section className="border p-4.5" style={{ background: 'var(--r-surface)', borderColor: 'var(--r-border)', borderRadius: 'var(--r-radius)' }}>
                    <div className="mb-3 text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                      Конструктор метаданных карточки
                    </div>

                    <div className="space-y-2">
                      {cardFields.map((field) => (
                        <div key={field.id} className="grid grid-cols-[auto_1fr_140px_auto] items-center gap-2.5">
                          <input
                            type="checkbox"
                            checked={field.isEnabled}
                            onChange={(e) =>
                              onCardFieldsChange(
                                cardFields.map((f) => (f.id === field.id ? { ...f, isEnabled: e.target.checked } : f)),
                              )
                            }
                            aria-label={`Показать поле ${field.label}`}
                            className="h-4 w-4 accent-[var(--r-accent)]"
                          />
                          <input
                            type="text"
                            value={field.label}
                            onChange={(e) =>
                              onCardFieldsChange(
                                cardFields.map((f) => (f.id === field.id ? { ...f, label: e.target.value } : f)),
                              )
                            }
                            aria-label={`Название поля ${field.label}`}
                            className="h-8 border px-2.5 text-xs outline-none focus:border-[var(--r-accent)]"
                            style={{
                              background: 'var(--r-input)',
                              borderColor: 'var(--r-border)',
                              color: 'var(--r-text)',
                              borderRadius: 'var(--r-radius-inner)',
                            }}
                          />
                          <input
                            type="text"
                            value={field.customValue}
                            placeholder={field.key === 'custom' ? 'Значение' : 'Авто'}
                            disabled={field.key !== 'custom'}
                            onChange={(e) =>
                              onCardFieldsChange(
                                cardFields.map((f) => (f.id === field.id ? { ...f, customValue: e.target.value } : f)),
                              )
                            }
                            className="h-8 border px-2.5 text-xs outline-none disabled:opacity-45 focus:border-[var(--r-accent)]"
                            style={{
                              background: 'var(--r-input)',
                              borderColor: 'var(--r-border)',
                              color: 'var(--r-text)',
                              borderRadius: 'var(--r-radius-inner)',
                            }}
                          />
                          <button
                            type="button"
                            onClick={() => onCardFieldsChange(cardFields.filter((f) => f.id !== field.id))}
                            aria-label={`Удалить поле ${field.label}`}
                            className="flex h-8 w-8 cursor-pointer items-center justify-center border transition-colors hover:border-[#E11D48] hover:text-[#E11D48]"
                            style={{
                              background: 'var(--r-elevated)',
                              borderColor: 'var(--r-border)',
                              color: 'var(--r-text-secondary)',
                              borderRadius: 'var(--r-radius-inner)',
                            }}
                          >
                            <Trash2 className="h-3.5 w-3.5" />
                          </button>
                        </div>
                      ))}
                    </div>

                    <div className="mt-4 flex flex-col gap-2 border-t pt-3.5 sm:flex-row" style={{ borderColor: 'var(--r-border)' }}>
                      <input
                        type="text"
                        value={newFieldLabel}
                        onChange={(e) => setNewFieldLabel(e.target.value)}
                        placeholder="Новое поле (напр. Камера)"
                        aria-label="Название нового поля"
                        className="h-9 flex-1 border px-2.5 text-xs outline-none focus:border-[var(--r-accent)]"
                        style={{
                          background: 'var(--r-input)',
                          borderColor: 'var(--r-border)',
                          color: 'var(--r-text)',
                          borderRadius: 'var(--r-radius-inner)',
                        }}
                      />
                      <input
                        type="text"
                        value={newFieldValue}
                        onChange={(e) => setNewFieldValue(e.target.value)}
                        placeholder="Значение (напр. Leica Q3)"
                        aria-label="Значение нового поля"
                        className="h-9 w-full border px-2.5 text-xs outline-none sm:w-44 focus:border-[var(--r-accent)]"
                        style={{
                          background: 'var(--r-input)',
                          borderColor: 'var(--r-border)',
                          color: 'var(--r-text)',
                          borderRadius: 'var(--r-radius-inner)',
                        }}
                      />
                      <button
                        type="button"
                        onClick={handleAddField}
                        className="inline-flex h-9 cursor-pointer items-center justify-center gap-1.5 px-4 text-xs font-semibold whitespace-nowrap transition-all active:scale-[0.98]"
                        style={{
                          background: 'var(--r-accent)',
                          color: 'var(--r-accent-text)',
                          borderRadius: 'var(--r-radius-inner)',
                        }}
                      >
                        <Plus className="h-3.5 w-3.5" />
                        <span>Добавить поле</span>
                      </button>
                    </div>
                    {settingsNotice && (
                      <p className="mt-2.5 text-xs" style={{ color: 'var(--r-success)' }}>
                        {settingsNotice}
                      </p>
                    )}
                  </section>
                </div>
              )}

              {activeTab === 'TabPersonalize' && (
                <div className="max-w-[780px] space-y-4" data-testid="tab-personalize">
                  <div>
                    <h2 className="text-[22px] font-bold tracking-tight" style={{ color: 'var(--r-text)' }}>
                      Персонализация
                    </h2>
                    <p className="mt-1 text-[13px]" style={{ color: 'var(--r-text-secondary)' }}>
                      Темы оформления, шрифт, скругления и режим производительности.
                    </p>
                  </div>

                  {/* 6 Themes */}
                  <section className="border p-4.5" style={{ background: 'var(--r-surface)', borderColor: 'var(--r-border)', borderRadius: 'var(--r-radius)' }}>
                    <div className="mb-3 text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                      Тема оформления (6 тем)
                    </div>
                    <div className="grid grid-cols-1 gap-2.5 sm:grid-cols-2 lg:grid-cols-3">
                      {RORNO_THEMES.map((theme) => {
                        const active = theme.id === themeId;
                        return (
                          <button
                            key={theme.id}
                            type="button"
                            onClick={() => onThemeChange(theme.id)}
                            aria-pressed={active}
                            className="cursor-pointer border p-3.5 text-left transition-all active:scale-[0.985]"
                            style={{
                              borderRadius: 'var(--r-radius-inner)',
                              background: active ? 'var(--r-nav-active)' : 'var(--r-elevated)',
                              borderColor: active ? 'var(--r-accent)' : 'var(--r-border)',
                            }}
                          >
                            <div className="flex items-center justify-between gap-2">
                              <span className="text-[13.5px] font-semibold" style={{ color: 'var(--r-text)' }}>
                                {theme.name}
                              </span>
                              <div className="flex items-center gap-1">
                                {theme.swatches.map((hex) => (
                                  <span
                                    key={hex}
                                    className="h-3.5 w-3.5 rounded-sm border border-white/15"
                                    style={{ background: hex }}
                                  />
                                ))}
                              </div>
                            </div>
                            <div className="font-mono-tabular mt-1.5 text-[10.5px]" style={{ color: 'var(--r-text-muted)' }}>
                              {theme.subtitle}
                            </div>
                          </button>
                        );
                      })}
                    </div>
                  </section>

                  {/* Font & Corner Radius */}
                  <section className="space-y-4 border p-4.5" style={{ background: 'var(--r-surface)', borderColor: 'var(--r-border)', borderRadius: 'var(--r-radius)' }}>
                    <div>
                      <label htmlFor="app-font-select" className="mb-1.5 block text-[10.5px] font-semibold uppercase tracking-[0.06em]" style={{ color: 'var(--r-text-muted)' }}>
                        Шрифт интерфейса (AppFont)
                      </label>
                      <select
                        id="app-font-select"
                        value={appFont}
                        onChange={(e) => onFontChange(e.target.value)}
                        className="h-9 w-full max-w-[300px] border px-3 text-[13px] outline-none"
                        style={{
                          background: 'var(--r-input)',
                          borderColor: 'var(--r-border)',
                          color: 'var(--r-text)',
                          borderRadius: 'var(--r-radius-inner)',
                        }}
                      >
                        {AVAILABLE_FONTS.map((f) => (
                          <option key={f.label} value={f.css}>
                            {f.label}
                          </option>
                        ))}
                      </select>
                    </div>

                    <div>
                      <div className="mb-1.5 flex items-center justify-between text-xs">
                        <span style={{ color: 'var(--r-text-secondary)' }}>Скругление углов</span>
                        <span className="font-mono-tabular font-semibold" style={{ color: 'var(--r-text)' }}>
                          {cornerRadius} px
                        </span>
                      </div>
                      <input
                        type="range"
                        min={0}
                        max={20}
                        value={cornerRadius}
                        onChange={(e) => onCornerRadiusChange(Number(e.target.value))}
                        aria-label="Скругление углов в пикселях"
                        className="rorno-slider"
                      />
                    </div>
                  </section>

                  {/* Performance Mode */}
                  <section className="border p-4.5" style={{ background: 'var(--r-surface)', borderColor: 'var(--r-border)', borderRadius: 'var(--r-radius)' }}>
                    <label className="flex cursor-pointer items-start gap-3">
                      <input
                        type="checkbox"
                        checked={performanceMode}
                        onChange={(e) => onPerformanceModeChange(e.target.checked)}
                        className="mt-0.5 h-4 w-4 accent-[var(--r-accent)]"
                      />
                      <div>
                        <div className="text-[13.5px] font-semibold" style={{ color: 'var(--r-text)' }}>
                          Жёсткий режим производительности
                        </div>
                        <p className="mt-0.5 text-xs" style={{ color: 'var(--r-text-muted)' }}>
                          Отключает BlurEffect, тени и плавные анимации для максимальной отзывчивости.
                        </p>
                      </div>
                    </label>
                  </section>
                </div>
              )}
            </div>
          </main>
        </div>

        {/* Transient Hotkey Toast */}
        {toast && (
          <div
            role="status"
            aria-live="polite"
            className="rorno-view-enter pointer-events-none fixed right-6 bottom-6 z-40 border px-3.5 py-2 text-xs font-medium"
            style={{
              background: 'var(--r-elevated)',
              borderColor: 'var(--r-border)',
              color: 'var(--r-text)',
              borderRadius: 'var(--r-radius-inner)',
              boxShadow: 'var(--r-shadow)',
            }}
          >
            {toast}
          </div>
        )}

        {/* Hotkeys Reference Overlay */}
        {showHotkeys && (
          <div
            className="fixed inset-0 z-50 flex items-center justify-center bg-black/60 p-4 backdrop-blur-xs"
            onClick={() => setShowHotkeys(false)}
          >
            <div
              role="dialog"
              aria-modal="true"
              aria-label="Горячие клавиши Rorno"
              className="rorno-welcome-enter w-full max-w-[500px] overflow-hidden border p-6"
              style={{
                background: 'var(--r-surface)',
                borderColor: 'var(--r-border)',
                borderRadius: 'var(--r-radius)',
                boxShadow: 'var(--r-shadow)',
              }}
              onClick={(e) => e.stopPropagation()}
            >
              <div className="flex items-center justify-between gap-3">
                <div className="flex items-center gap-2.5">
                  <Keyboard className="h-4 w-4" style={{ color: 'var(--r-accent)' }} />
                  <h3 className="text-base font-bold" style={{ color: 'var(--r-text)' }}>
                    Горячие клавиши
                  </h3>
                </div>
                <button
                  type="button"
                  onClick={() => setShowHotkeys(false)}
                  aria-label="Закрыть справку клавиш"
                  className="flex h-8 w-8 cursor-pointer items-center justify-center rounded-md hover:bg-[var(--r-hover)]"
                  style={{ color: 'var(--r-text-secondary)' }}
                >
                  <X className="h-4 w-4" />
                </button>
              </div>

              <div className="mt-4 divide-y" style={{ borderColor: 'var(--r-border)' }}>
                {HOTKEY_GUIDE.map((item) => (
                  <div
                    key={item.key}
                    className="flex items-center justify-between gap-4 border-b py-2.5 last:border-b-0"
                    style={{ borderColor: 'var(--r-border)' }}
                  >
                    <span className="text-xs" style={{ color: 'var(--r-text-secondary)' }}>
                      {item.desc}
                    </span>
                    <kbd
                      className="font-mono-tabular shrink-0 border px-2 py-0.5 text-[11px] font-semibold"
                      style={{
                        background: 'var(--r-elevated)',
                        borderColor: 'var(--r-border)',
                        color: 'var(--r-accent)',
                        borderRadius: '5px',
                      }}
                    >
                      {item.key}
                    </kbd>
                  </div>
                ))}
              </div>
            </div>
          </div>
        )}
        {/* Fullscreen Media Viewer */}
        {viewerIndex !== null && visibleCards[viewerIndex] && (
          <MediaViewerModal
            posts={visibleCards}
            activeIndex={viewerIndex}
            onIndexChange={(nextIdx) => {
              setViewerIndex(nextIdx);
              setFocusedIndex(nextIdx);
            }}
            onClose={() => setViewerIndex(null)}
            onToggleLike={handleToggleLike}
            onDownload={handleDownload}
          />
        )}
      </div>
    </div>
  );
}
