import { mount } from 'svelte';
import '../styles/base.css';
import './theme.css';
import { ViewerSession } from './session.svelte';
import Viewer from './Viewer.svelte';

const target = document.getElementById('viewer');
if (target === null) {
  throw new Error('The #viewer element is missing.');
}

const session = new ViewerSession();
mount(Viewer, { target, props: { session, root: document.documentElement } });
void session.start();
