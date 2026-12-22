import { useEffect, useState } from 'react';
import { NavLink, Outlet } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { api, keys } from '../../api/endpoints';
import { Icon, type IconName } from '../ui/Icon';
import { Badge } from '../ui/primitives';

type Theme = 'light' | 'dark' | 'system';

const THEME_KEY = 'aida-theme';

function readStoredTheme(): Theme {
  try {
    const stored = window.localStorage.getItem(THEME_KEY);
    return stored === 'light' || stored === 'dark' ? stored : 'system';
  } catch {
    return 'system';
  }
}

/**
 * Applies the theme by stamping data-theme on the root element; "system" removes the stamp and
 * lets prefers-color-scheme decide. Every colour is a token, so this one attribute is the switch.
 */
function useTheme(): [Theme, (theme: Theme) => void] {
  const [theme, setTheme] = useState<Theme>(readStoredTheme);

  useEffect(() => {
    const root = document.documentElement;

    if (theme === 'system') {
      root.removeAttribute('data-theme');
    } else {
      root.setAttribute('data-theme', theme);
    }

    try {
      window.localStorage.setItem(THEME_KEY, theme);
    } catch {
      // Storage can be unavailable (private mode); the theme still applies for this session.
    }
  }, [theme]);

  return [theme, setTheme];
}

const navigation: { to: string; label: string; icon: IconName }[] = [
  { to: '/dashboard', label: 'Dashboard', icon: 'dashboard' },
  { to: '/datasets', label: 'Datasets', icon: 'database' },
];

export function AppLayout() {
  const [theme, setTheme] = useTheme();
  const dashboard = useQuery({ queryKey: keys.dashboard, queryFn: api.dashboard, staleTime: 30_000 });

  const nextTheme: Theme = theme === 'dark' ? 'light' : 'dark';

  return (
    <div className="app-shell">
      <nav className="sidebar" aria-label="Main">
        <NavLink to="/dashboard" className="brand" style={{ textDecoration: 'none' }}>
          <span className="brand-mark">
            <Icon name="chart" size={16} />
          </span>
          AI Data Analyst
        </NavLink>

        <span className="nav-section">Workspace</span>
        {navigation.map((item) => (
          <NavLink key={item.to} to={item.to} className={({ isActive }) => `nav-link${isActive ? ' active' : ''}`}>
            <Icon name={item.icon} />
            {item.label}
          </NavLink>
        ))}

        <div className="sidebar-footer">
          <div className="row small secondary">
            {dashboard.data?.aiEnabled ? (
              <Badge tone="accent">
                <Icon name="sparkles" size={12} /> {dashboard.data.aiModel}
              </Badge>
            ) : (
              <Badge>
                <Icon name="chart" size={12} /> Statistical mode
              </Badge>
            )}
          </div>
          <button
            className="btn btn-ghost btn-sm"
            style={{ justifyContent: 'flex-start' }}
            onClick={() => setTheme(nextTheme)}
            aria-label={`Switch to ${nextTheme} theme`}
          >
            <Icon name={theme === 'dark' ? 'sun' : 'moon'} />
            {theme === 'dark' ? 'Light theme' : 'Dark theme'}
          </button>
        </div>
      </nav>

      <main className="main" id="main">
        <Outlet />
      </main>
    </div>
  );
}
