import { useSyncExternalStore } from 'react';
import { Moon, Sun } from 'lucide-react';
import { Button } from '@/components/ui/button';

const themeKey = 'shadowvale-theme';

// Lay giao dien dang ap dung tren trang.
function isDark() {
  return document.documentElement.classList.contains('dark');
}

// Dong bo nut chuyen giao dien giua cac man hinh va tab.
function subscribeToTheme(onChange: () => void) {
  const observer = new MutationObserver(onChange);
  observer.observe(document.documentElement, { attributeFilter: ['class'] });

  function syncStoredTheme(event: StorageEvent) {
    if (event.storageArea === localStorage && (event.key === themeKey || event.key === null)) {
      document.documentElement.classList.toggle('dark', event.newValue === 'dark');
    }
  }

  window.addEventListener('storage', syncStoredTheme);
  return () => {
    observer.disconnect();
    window.removeEventListener('storage', syncStoredTheme);
  };
}

// Chuyen va luu giao dien sang hoac toi.
export function ThemeToggle({ className }: { className?: string }) {
  const dark = useSyncExternalStore(subscribeToTheme, isDark);

  function toggleTheme() {
    const next = !dark;
    document.documentElement.classList.toggle('dark', next);
    try {
      localStorage.setItem(themeKey, next ? 'dark' : 'light');
    } catch {
      // Van doi giao dien khi trinh duyet chan luu tuy chon.
    }
  }

  return (
    <Button type="button" variant="outline" size="icon" className={className} aria-label="Dark mode"
      aria-pressed={dark} title={dark ? 'Switch to light theme' : 'Switch to dark theme'} onClick={toggleTheme}>
      {dark ? <Sun aria-hidden="true" /> : <Moon aria-hidden="true" />}
    </Button>
  );
}
