// Self-hosted fonts with full Vietnamese diacritics (GD1 & kho-thanh-phan.md §6)
import '@fontsource/be-vietnam-pro/400.css';
import '@fontsource/be-vietnam-pro/500.css';
import '@fontsource/be-vietnam-pro/600.css';
import '@fontsource/be-vietnam-pro/700.css';
import '@fontsource/nunito/700.css';
import '@fontsource/nunito/800.css';
import '@fontsource/jetbrains-mono/500.css';

// Design System Stylesheets (mapped 1:1 from docs/DESIGN.md)
import './styles/tokens.css';
import './styles/base.css';
import './styles/shell.css';
import './styles/playground.css';
import './styles/spritesheet.css';
import './styles/mechanism.css';
import './styles/customize.css';

import { StudioApp } from './App';

const root = document.getElementById('app');
if (root) {
  const app = new StudioApp();
  void app.mount(root);
}
