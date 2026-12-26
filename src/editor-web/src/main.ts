import './styles.css';
import { Editor, Extension, InputRule } from '@tiptap/core';
import StarterKit from '@tiptap/starter-kit';
import Image from '@tiptap/extension-image';
import Link from '@tiptap/extension-link';
import TaskList from '@tiptap/extension-task-list';
import TaskItem from '@tiptap/extension-task-item';
import Underline from '@tiptap/extension-underline';
import TextStyle from '@tiptap/extension-text-style';
import Color from '@tiptap/extension-color';
import Highlight from '@tiptap/extension-highlight';
import Placeholder from '@tiptap/extension-placeholder';
import { Fragment, Slice } from '@tiptap/pm/model';
import { EditorState } from '@tiptap/pm/state';
import { Markdown } from 'tiptap-markdown';
import { MathBlock } from './mathBlock';
import { MarkdownHeading, MarkdownParagraph, TextSize, resizeSelection, setLineLayout } from './textSize';

interface HostMessage {
  type:
    | 'load'
    | 'focus'
    | 'setTheme'
    | 'setTypography'
    | 'format'
    | 'setTextColor'
    | 'setHighlightColor'
    | 'insertImage'
    | 'insertLink'
    | 'pastePlainText';
  noteId?: string;
  markdown?: string;
  theme?: string;
  focus?: boolean;
  fontFamily?: string;
  fontSize?: number;
  command?: string;
  color?: string;
  src?: string;
  url?: string;
  text?: string;
  doubleClickMs?: number;
}

interface LinkContext {
  href: string;
  text: string;
}

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage(message: unknown): void;
        addEventListener(type: 'message', listener: (ev: { data: HostMessage }) => void): void;
      };
    };
    flushEditor?: (expectedNoteId?: string) => string | null;
    getLinkContext?: () => LinkContext;
  }
}

const postToHost = (payload: Record<string, unknown>) => {
  window.chrome?.webview?.postMessage(payload);
};

const escapeHtmlAttr = (value: string): string =>
  value
    .replace(/&/g, '&amp;')
    .replace(/"/g, '&quot;')
    .replace(/</g, '&lt;')
    .replace(/>/g, '&gt;');

const DEFAULT_FONT_FALLBACK = "'Segoe UI Variable Text', 'Segoe UI', sans-serif";

const formatFontFamilyStack = (fontFamily: string): string => {
  const trimmed = fontFamily.trim();
  if (!trimmed) {
    return DEFAULT_FONT_FALLBACK;
  }
  if (trimmed.includes(',')) {
    return trimmed;
  }
  const unquoted = trimmed
    .replace(/^['"]+|['"]+$/g, '')
    .replace(/\\/g, '\\\\')
    .replace(/'/g, "\\'");
  if (!unquoted) {
    return DEFAULT_FONT_FALLBACK;
  }
  return `'${unquoted}', ${DEFAULT_FONT_FALLBACK}`;
};

const isSafeUrl = (url: string): boolean => {
  const trimmed = url.trim();
  if (!trimmed) return false;
  const cleaned = trimmed.replace(/[\u0000-\u001f\s]+/g, '').toLowerCase();
  return (
    !cleaned.startsWith('javascript:') &&
    !cleaned.startsWith('vbscript:') &&
    !cleaned.startsWith('data:')
  );
};

const toHexByte = (value: number): string =>
  Math.max(0, Math.min(255, Math.round(value)))
    .toString(16)
    .padStart(2, '0');

let colorParserCtx: CanvasRenderingContext2D | null | undefined;

const parseRgbToHex = (value: string): string => {
  const match =
    /^rgba?\(\s*([0-9.]+%?)\s*[,\s]\s*([0-9.]+%?)\s*[,\s]\s*([0-9.]+%?)(?:\s*[,/]\s*([0-9.]+%?))?\s*\)$/i.exec(
      value
    );
  if (!match) return '';
  const parseChannel = (token: string): number =>
    token.endsWith('%') ? (parseFloat(token) / 100) * 255 : parseFloat(token);
  const r = parseChannel(match[1]);
  const g = parseChannel(match[2]);
  const b = parseChannel(match[3]);
  if (!Number.isFinite(r) || !Number.isFinite(g) || !Number.isFinite(b)) {
    return '';
  }
  return `#${toHexByte(r)}${toHexByte(g)}${toHexByte(b)}`.toUpperCase();
};

const normalizeColorToHex = (raw?: string | null): string => {
  const value = (raw ?? '').trim();
  if (!value) return '';

  const hex6 = /^#([0-9a-f]{6})$/i.exec(value);
  if (hex6) {
    return `#${hex6[1].toUpperCase()}`;
  }

  const hex3 = /^#([0-9a-f])([0-9a-f])([0-9a-f])$/i.exec(value);
  if (hex3) {
    return `#${hex3[1]}${hex3[1]}${hex3[2]}${hex3[2]}${hex3[3]}${hex3[3]}`.toUpperCase();
  }

  const hex8 = /^#([0-9a-f]{6})[0-9a-f]{2}$/i.exec(value);
  if (hex8) {
    return `#${hex8[1].toUpperCase()}`;
  }

  const rgbHex = parseRgbToHex(value);
  if (rgbHex) {
    return rgbHex;
  }

  if (colorParserCtx === undefined) {
    colorParserCtx = document.createElement('canvas').getContext('2d');
  }
  if (!colorParserCtx) return '';

  colorParserCtx.fillStyle = '#010203';
  colorParserCtx.fillStyle = value;
  let parsed = colorParserCtx.fillStyle;
  if (parsed === '#010203') {
    colorParserCtx.fillStyle = '#040506';
    colorParserCtx.fillStyle = value;
    if (colorParserCtx.fillStyle === '#040506') {
      return '';
    }
    parsed = colorParserCtx.fillStyle;
  }

  if (parsed.startsWith('#') && parsed.length === 7) {
    return parsed.toUpperCase();
  }
  return parseRgbToHex(parsed);
};

const isImageOnlyHtml = (html: string): boolean => {
  const trimmed = html.trim();
  if (!trimmed) return true;

  const doc = new DOMParser().parseFromString(trimmed, 'text/html');
  const body = doc.body;
  if (!body) return true;

  body.querySelectorAll('style, script, meta, link, title').forEach((el) => el.remove());

  const visibleText = (body.textContent ?? '').replace(/\u00a0/g, ' ').trim();
  if (visibleText.length > 0) {
    return false;
  }

  const imgs = body.querySelectorAll('img');
  if (imgs.length === 0) {
    return false;
  }

  if (body.querySelector('table, ul, ol, pre, blockquote, hr, video, audio, iframe')) {
    return false;
  }

  return true;
};

const inferImageMimeType = (file: File): string => {
  if (file.type && file.type.startsWith('image/')) {
    return file.type;
  }
  const lowerName = file.name.toLowerCase();
  if (lowerName.endsWith('.jpg') || lowerName.endsWith('.jpeg')) return 'image/jpeg';
  if (lowerName.endsWith('.webp')) return 'image/webp';
  if (lowerName.endsWith('.gif')) return 'image/gif';
  if (lowerName.endsWith('.svg')) return 'image/svg+xml';
  if (lowerName.endsWith('.bmp')) return 'image/bmp';
  return 'image/png';
};

const isImageFile = (file: File): boolean =>
  file.type.startsWith('image/') ||
  (!file.type && /\.(png|jpe?g|webp|gif|svg|bmp)$/i.test(file.name));

const ResizableImage = Image.extend({
  addAttributes() {
    return {
      ...this.parent?.(),
      width: {
        default: null,
        parseHTML: (element: HTMLElement) => {
          const attrWidth = element.getAttribute('width');
          if (attrWidth) return attrWidth;
          const styleWidth = element.style?.width;
          return styleWidth || null;
        },
        renderHTML: (attributes: Record<string, unknown>) => {
          const width = attributes.width as string | null | undefined;
          if (!width) return {};
          return {
            width,
            style: `width: ${width};`,
          };
        },
      },
    };
  },

  addStorage() {
    return {
      markdown: {
        serialize(
          state: { write: (text: string) => void; esc: (text: string) => string },
          node: { attrs: Record<string, string | null | undefined> }
        ) {
          const src = node.attrs.src ?? '';
          const alt = node.attrs.alt ?? '';
          const title = node.attrs.title ?? '';
          const width = node.attrs.width;

          if (width) {
            const titleAttr = title ? ` title="${escapeHtmlAttr(title)}"` : '';
            state.write(
              `<img src="${escapeHtmlAttr(src)}" alt="${escapeHtmlAttr(alt)}"${titleAttr} width="${escapeHtmlAttr(width)}" style="width: ${escapeHtmlAttr(width)};" />`
            );
          } else {
            const titlePart = title ? ` "${title.replace(/"/g, '\\"')}"` : '';
            state.write(`![${state.esc(alt)}](${src}${titlePart})`);
          }
        },
        parse: {},
      },
    };
  },

  addNodeView() {
    return ({ editor, node, getPos }) => {
      let currentNode = node;

      const wrapper = document.createElement('div');
      wrapper.className = 'resizable-image-wrapper';
      wrapper.contentEditable = 'false';

      const img = document.createElement('img');
      img.className = 'resizable-image';
      img.draggable = false;

      const handle = document.createElement('span');
      handle.className = 'image-resize-handle';
      handle.title = 'Drag to resize';

      const toolbar = document.createElement('div');
      toolbar.className = 'image-size-toolbar';

      const commitWidth = (newWidth: string | null) => {
        if (typeof getPos !== 'function') return;
        const pos = getPos();
        if (typeof pos !== 'number') return;
        editor.view.dispatch(
          editor.view.state.tr.setNodeMarkup(pos, undefined, {
            ...currentNode.attrs,
            width: newWidth,
          })
        );
      };

      const presets: Array<{ label: string; width: string | null }> = [
        { label: '50%', width: '50%' },
        { label: '75%', width: '75%' },
        { label: '100%', width: null },
      ];

      for (const preset of presets) {
        const btn = document.createElement('button');
        btn.type = 'button';
        btn.className = 'image-size-btn';
        btn.textContent = preset.label;
        btn.addEventListener('mousedown', (ev) => {
          ev.preventDefault();
          ev.stopPropagation();
          commitWidth(preset.width);
        });
        toolbar.appendChild(btn);
      }

      const syncAttrs = (n: typeof currentNode) => {
        currentNode = n;
        img.src = (n.attrs.src as string) ?? '';
        img.alt = (n.attrs.alt as string) ?? '';
        if (n.attrs.title) {
          img.title = n.attrs.title as string;
        }
        const width = n.attrs.width as string | null | undefined;
        if (width) {
          wrapper.style.width = width;
          img.style.width = '100%';
        } else {
          wrapper.style.width = '';
          img.style.width = '';
        }
      };

      syncAttrs(node);

      handle.addEventListener('pointerdown', (startEvent: PointerEvent) => {
        startEvent.preventDefault();
        startEvent.stopPropagation();

        const startX = startEvent.clientX;
        const startWidth = img.getBoundingClientRect().width;
        const editorEl = document.querySelector('#editor-root') as HTMLElement | null;
        const maxWidth = editorEl ? Math.max(120, editorEl.clientWidth - 32) : 600;

        wrapper.classList.add('is-resizing');
        let latestWidth = startWidth;

        const onPointerMove = (moveEvent: PointerEvent) => {
          const deltaX = moveEvent.clientX - startX;
          latestWidth = Math.min(maxWidth, Math.max(60, startWidth + deltaX));
          wrapper.style.width = `${Math.round(latestWidth)}px`;
          img.style.width = '100%';
        };

        const onPointerUp = () => {
          wrapper.classList.remove('is-resizing');
          window.removeEventListener('pointermove', onPointerMove);
          window.removeEventListener('pointerup', onPointerUp);
          commitWidth(`${Math.round(latestWidth)}px`);
        };

        window.addEventListener('pointermove', onPointerMove);
        window.addEventListener('pointerup', onPointerUp);
      });

      wrapper.appendChild(img);
      wrapper.appendChild(toolbar);
      wrapper.appendChild(handle);

      return {
        dom: wrapper,
        update(updatedNode) {
          if (updatedNode.type !== currentNode.type) {
            return false;
          }
          syncAttrs(updatedNode);
          return true;
        },
        selectNode() {
          wrapper.classList.add('is-selected');
        },
        deselectNode() {
          wrapper.classList.remove('is-selected');
        },
      };
    };
  },
});

// Markdown reads "- a" followed by "- [ ] b" as a single list, and tiptap-markdown then tags all of
// it as a task list. A task list cannot start with a plain bullet, so ProseMirror would add an empty
// checkbox every time the note is opened. Split those lists into plain and task runs instead.
const SplitMixedLists = Extension.create({
  name: 'splitMixedLists',
  addStorage() {
    return {
      markdown: {
        parse: {
          updateDOM(element: HTMLElement) {
            element.querySelectorAll('ul.contains-task-list').forEach((list) => {
              const isTask = (item: Element) => item.classList.contains('task-list-item');
              const items = Array.from(list.children);
              if (items.every(isTask)) return;

              let run: Element | null = null;
              let runIsTask = false;
              for (const item of items) {
                if (!run || runIsTask !== isTask(item)) {
                  runIsTask = isTask(item);
                  run = list.cloneNode(false) as Element;
                  if (!runIsTask) {
                    run.classList.remove('contains-task-list');
                    run.removeAttribute('data-type');
                  }
                  list.before(run);
                }
                run.append(item);
              }
              list.remove();
            });
          },
        },
      },
    };
  },
});

// Typing "- [ ] " first turns "- " into a bullet item, where the stock "[ ] " rule cannot wrap the
// paragraph. This rule converts that bullet (or numbered) item into a task item. Inside an existing
// task item, retyping the prefix out of habit is simply absorbed.
const MarkdownTaskItem = TaskItem.extend({
  addInputRules() {
    return [
      new InputRule({
        find: /^\s*(?:[-*+]\s+)?\[([ xX])?\]\s$/,
        handler: ({ state, range, match, chain }) => {
          const $from = state.doc.resolve(range.from);
          const itemType = $from.depth >= 2 && $from.index(-1) === 0 ? $from.node(-1).type.name : '';
          if (itemType !== 'listItem' && itemType !== 'taskItem') {
            return null;
          }

          const checked = match[1]?.toLowerCase() === 'x';
          const edit = chain().deleteRange(range);
          (itemType === 'listItem' ? edit.toggleTaskList() : edit)
            .updateAttributes('taskItem', { checked })
            .run();
        },
      }),
      ...(this.parent?.() ?? []),
    ];
  },
});

let activeNoteId: string | null = null;
let hasLoaded = false;
let isDirty = false;
let editedSinceLoad = false;
let suppressUpdate = false;
let debounceHandle: number | undefined;
let selectionDebounceHandle: number | undefined;

const editorRoot = document.querySelector('#editor-root') as HTMLElement;

const serializeMarkdown = (ed: Editor): string => {
  const storage = ed.storage as Record<string, { getMarkdown?: () => string }>;
  return storage.markdown?.getMarkdown?.() ?? ed.getText();
};

const sendImageFileToHost = (file: File) => {
  const targetNoteId = activeNoteId;
  const reader = new FileReader();
  reader.onload = () => {
    if (typeof reader.result === 'string') {
      postToHost({
        type: 'saveImageDataUrl',
        noteId: targetNoteId,
        mimeType: inferImageMimeType(file),
        dataUrl: reader.result,
      });
    }
  };
  reader.readAsDataURL(file);
};

const lineAttribute = (ed: Editor, name: string): string | null =>
  (ed.state.selection.$from.parent.attrs[name] as string | null | undefined) ?? null;

const postSelectionState = (ed: Editor) => {
  const textStyleAttrs = ed.getAttributes('textStyle') as { color?: string };
  postToHost({
    type: 'selectionState',
    bold: ed.isActive('bold'),
    italic: ed.isActive('italic'),
    underline: ed.isActive('underline'),
    strike: ed.isActive('strike'),
    highlight: ed.isActive('highlight'),
    bulletList: ed.isActive('bulletList'),
    orderedList: ed.isActive('orderedList'),
    taskList: ed.isActive('taskList'),
    heading1: ed.isActive('heading', { level: 1 }),
    heading2: ed.isActive('heading', { level: 2 }),
    heading3: ed.isActive('heading', { level: 3 }),
    blockquote: ed.isActive('blockquote'),
    link: ed.isActive('link'),
    codeBlock: ed.isActive('codeBlock'),
    mathBlock: ed.isActive('mathBlock'),
    textColor: normalizeColorToHex(textStyleAttrs.color),
    textAlign: lineAttribute(ed, 'textAlign') ?? 'left',
    lineSpacing: lineAttribute(ed, 'lineSpacing') ?? '1.5',
  });
};

const emitSelectionState = (ed: Editor, immediate = false) => {
  window.clearTimeout(selectionDebounceHandle);
  selectionDebounceHandle = undefined;
  if (immediate) {
    postSelectionState(ed);
    return;
  }
  selectionDebounceHandle = window.setTimeout(() => {
    selectionDebounceHandle = undefined;
    postSelectionState(ed);
  }, 30);
};

const editor = new Editor({
  element: editorRoot,
  extensions: [
    StarterKit.configure({ paragraph: false, heading: false }),
    MarkdownParagraph,
    MarkdownHeading,
    MathBlock,
    Underline,
    TextStyle,
    Color,
    TextSize,
    Highlight.configure({ multicolor: true }),
    Link.configure({
      openOnClick: false,
      autolink: true,
    }),
    ResizableImage.configure({
      inline: false,
      allowBase64: true,
    }),
    TaskList,
    SplitMixedLists,
    MarkdownTaskItem.configure({ nested: true }),
    Placeholder.configure({
      placeholder:
        document.documentElement.dataset.compact === 'true'
          ? 'Write something to remember…'
          : 'Write a note… supports Markdown, lists, links, and images',
    }),
    Markdown.configure({
      html: true,
      tightLists: true,
      transformPastedText: true,
      transformCopiedText: true,
    }),
  ],
  editorProps: {
    // Copied plain text shows empty lines as empty lines, not as the HTML that stores them.
    clipboardTextSerializer: (slice) => {
      const { serializer } = editor.storage.markdown as { serializer: { serialize(content: unknown): string } };
      return serializer
        .serialize(slice.content)
        .replace(/^<p(?: style="[^"]*")?><\/p>$|<span data-line="[^"]*"><\/span>/gm, '');
    },
    // Only text copied from a note keeps its size; web and Office pages would bring theirs along.
    transformPastedHTML: (html) =>
      html.includes('data-pm-slice')
        ? html
        : html.replace(/(?:font-size|text-align|line-height)\s*:[^;"']*;?/gi, ''),
    handlePaste(_view, event) {
      const dt = event.clipboardData;
      if (!dt) return false;

      const imageFiles: File[] = [];
      for (const item of Array.from(dt.items ?? [])) {
        if (item.kind === 'file' && item.type.startsWith('image/')) {
          const file = item.getAsFile();
          if (file) {
            imageFiles.push(file);
          }
        }
      }

      if (imageFiles.length === 0) {
        return false;
      }

      const plainText = dt.getData('text/plain').trim();
      const html = dt.getData('text/html').trim();

      // Only intercept clipboard images when there is no meaningful text/HTML
      // (HTML that only wraps <img> elements is treated as image-only).
      const hasMeaningfulPlainText = plainText.length > 0;
      const hasMeaningfulHtml = html.length > 0 && !isImageOnlyHtml(html);

      if (hasMeaningfulPlainText || hasMeaningfulHtml) {
        return false;
      }

      event.preventDefault();
      for (const file of imageFiles) {
        sendImageFileToHost(file);
      }
      return true;
    },
  },
  content: '',
  onUpdate: () => {
    if (suppressUpdate) return;
    isDirty = true;
    editedSinceLoad = true;
    window.clearTimeout(debounceHandle);
    debounceHandle = window.setTimeout(() => {
      flushContent();
    }, 80);
  },
  onTransaction: ({ editor: ed, transaction }) => {
    if (suppressUpdate) return;
    if (transaction.docChanged || transaction.selectionSet || transaction.storedMarksSet) {
      emitSelectionState(ed, Boolean(transaction.storedMarksSet || !transaction.docChanged));
    }
  },
});

const flushContent = () => {
  window.clearTimeout(debounceHandle);
  debounceHandle = undefined;

  if (!isDirty || (!activeNoteId && !hasLoaded)) {
    return;
  }

  isDirty = false;
  postToHost({
    type: 'contentChanged',
    noteId: activeNoteId,
    markdown: serializeMarkdown(editor),
  });
};

// Returns null when the user has not edited the note or the editor still holds another one, so the
// host never saves an unloaded, unrelated or merely re-serialized document.
window.flushEditor = (expectedNoteId) => {
  flushContent();
  if (!hasLoaded || !editedSinceLoad) return null;
  if (expectedNoteId && activeNoteId !== expectedNoteId) return null;
  return serializeMarkdown(editor);
};

window.getLinkContext = () => {
  const attrs = editor.getAttributes('link') as { href?: string };
  const { from, to } = editor.state.selection;
  const text = from !== to ? editor.state.doc.textBetween(from, to, ' ') : '';
  return { href: attrs.href ?? '', text };
};

window.addEventListener('blur', () => {
  flushContent();
});

document.addEventListener('visibilitychange', () => {
  if (document.hidden) {
    flushContent();
  }
});

window.addEventListener('pagehide', () => {
  flushContent();
});

// Ctrl+Shift+L/E/R/J aligns and Ctrl+1/2/5 spaces the selected lines.
const ALIGN_KEYS: Record<string, string | null> = { KeyL: null, KeyE: 'center', KeyR: 'right', KeyJ: 'justify' };
const SPACING_KEYS: Record<string, string | null> = { Digit1: '1', Digit2: '2', Digit5: null };

// Ctrl+Click / Cmd+Click opens links externally via the native host
editorRoot.addEventListener('click', (event: MouseEvent) => {
  if (!(event.ctrlKey || event.metaKey)) return;
  const target = event.target as HTMLElement | null;
  const anchor = target?.closest('a[href]') as HTMLAnchorElement | null;
  if (!anchor) return;
  const rawHref = (anchor.getAttribute('href') ?? '').trim();
  if (!rawHref || !isSafeUrl(rawHref) || !isSafeUrl(anchor.href)) return;
  event.preventDefault();
  event.stopPropagation();
  postToHost({ type: 'openExternalUrl', url: anchor.href });
});

// The Hub opens a note on the first click; a second one arriving here completes a double-click.
let doubleClickDeadline = 0;

document.addEventListener(
  'mousedown',
  (event: MouseEvent) => {
    if (event.button !== 0 || performance.now() > doubleClickDeadline) return;
    doubleClickDeadline = 0;
    event.preventDefault();
    postToHost({ type: 'popOut' });
  },
  { capture: true }
);

document.addEventListener(
  'keydown',
  (event: KeyboardEvent) => {
    if (!(event.ctrlKey || event.metaKey) || event.altKey) return;

    if (event.key === '+' || event.key === '=' || event.code === 'NumpadAdd') {
      event.preventDefault();
      resizeSelection(editor, 1);
    } else if (event.key === '-' || event.code === 'NumpadSubtract') {
      event.preventDefault();
      resizeSelection(editor, -1);
    } else if (event.key === '0' || event.code === 'Numpad0') {
      event.preventDefault();
      resizeSelection(editor, 0);
    } else if (event.shiftKey && event.code in ALIGN_KEYS) {
      event.preventDefault();
      event.stopPropagation();
      setLineLayout(editor, { textAlign: ALIGN_KEYS[event.code] });
    } else if (!event.shiftKey && event.code in SPACING_KEYS) {
      event.preventDefault();
      event.stopPropagation();
      setLineLayout(editor, { lineSpacing: SPACING_KEYS[event.code] });
    }
  },
  { capture: true }
);

// Intercept dragged-and-dropped files: block ALL file drops from navigating WebView2,
// and highlight/insert only when image files are dragged.
let dragDepth = 0;

const hasFiles = (dt: DataTransfer | null): boolean =>
  Boolean(dt && Array.from(dt.types ?? []).includes('Files'));

const hasImageFiles = (dt: DataTransfer | null): boolean => {
  if (!dt) return false;
  if (dt.files && dt.files.length > 0) {
    return Array.from(dt.files).some((f) => isImageFile(f));
  }
  if (dt.items && dt.items.length > 0) {
    let sawFileItem = false;
    for (const item of dt.items) {
      if (item.kind === 'file') {
        sawFileItem = true;
        if (item.type.startsWith('image/')) {
          return true;
        }
      }
    }
    if (sawFileItem) {
      return false;
    }
  }
  return false;
};

document.addEventListener('dragenter', (event: DragEvent) => {
  if (!hasFiles(event.dataTransfer)) return;
  event.preventDefault();
  if (hasImageFiles(event.dataTransfer)) {
    dragDepth++;
    editorRoot.classList.add('is-drag-over');
  }
});

document.addEventListener('dragover', (event: DragEvent) => {
  if (!hasFiles(event.dataTransfer)) return;
  event.preventDefault();
  if (event.dataTransfer) {
    event.dataTransfer.dropEffect = hasImageFiles(event.dataTransfer) ? 'copy' : 'none';
  }
});

document.addEventListener('dragleave', () => {
  dragDepth = Math.max(0, dragDepth - 1);
  if (dragDepth === 0) {
    editorRoot.classList.remove('is-drag-over');
  }
});

document.addEventListener(
  'drop',
  (event: DragEvent) => {
    dragDepth = 0;
    editorRoot.classList.remove('is-drag-over');

    if (!hasFiles(event.dataTransfer)) return;

    event.preventDefault();
    event.stopPropagation();

    const files = event.dataTransfer?.files;
    if (!files || files.length === 0) return;

    const imageFiles = Array.from(files).filter((f) => isImageFile(f));
    for (const imgFile of imageFiles) {
      sendImageFileToHost(imgFile);
    }
  },
  { capture: true }
);

// Receive commands from the WPF host
window.chrome?.webview?.addEventListener('message', (event) => {
  const msg = event.data;
  if (!msg || typeof msg !== 'object') return;

  switch (msg.type) {
    case 'load': {
      // Flush pending dirty edits for the previous note before switching notes
      if (msg.noteId && activeNoteId && msg.noteId !== activeNoteId) {
        flushContent();
      } else {
        window.clearTimeout(debounceHandle);
        debounceHandle = undefined;
        isDirty = false;
      }

      activeNoteId = msg.noteId ?? activeNoteId;
      hasLoaded = true;
      doubleClickDeadline = performance.now() + (msg.doubleClickMs ?? 0);

      if (msg.theme) {
        document.documentElement.dataset.theme = msg.theme;
      }

      const nextMarkdown = msg.markdown ?? '';
      suppressUpdate = true;
      try {
        if (nextMarkdown === '') {
          editor.commands.clearContent(false);
        } else {
          editor.commands.setContent(nextMarkdown, false);
        }

        // Replace EditorState with a fresh instance so ProseMirror's undo/redo history
        // never leaks across notes or wipes a newly loaded note on Ctrl+Z.
        const freshState = EditorState.create({
          doc: editor.state.doc,
          schema: editor.state.schema,
          plugins: editor.state.plugins,
        });
        editor.view.updateState(freshState);
      } finally {
        suppressUpdate = false;
      }

      isDirty = false;
      editedSinceLoad = false;

      if (msg.focus) {
        editor.commands.focus('end');
      }
      emitSelectionState(editor, true);
      break;
    }

    case 'focus':
      editor.commands.focus('end');
      break;

    case 'setTheme':
      if (msg.theme) document.documentElement.dataset.theme = msg.theme;
      break;

    case 'setTypography':
      if (msg.fontFamily) {
        document.documentElement.style.setProperty(
          '--font-family',
          formatFontFamilyStack(msg.fontFamily)
        );
      }
      if (msg.fontSize) {
        document.documentElement.style.setProperty('--font-size', `${msg.fontSize}px`);
      }
      break;

    case 'insertImage':
      if (msg.src) {
        editor.chain().focus().setImage({ src: msg.src }).run();
      }
      break;

    case 'insertLink': {
      const url = (msg.url ?? '').trim();
      if (!url) {
        if (editor.state.selection.empty && editor.isActive('link')) {
          editor.chain().focus().extendMarkRange('link').unsetLink().run();
        } else {
          editor.chain().focus().unsetLink().run();
        }
        emitSelectionState(editor, true);
        break;
      }
      if (!isSafeUrl(url)) {
        break;
      }

      const providedText = (msg.text ?? '').trim();
      const { from, to, empty } = editor.state.selection;
      const selectedText = empty ? '' : editor.state.doc.textBetween(from, to, ' ');

      if (!empty) {
        if (providedText && providedText !== selectedText) {
          editor
            .chain()
            .focus()
            .insertContent({
              type: 'text',
              text: providedText,
              marks: [{ type: 'link', attrs: { href: url } }],
            })
            .run();
        } else {
          editor.chain().focus().setLink({ href: url }).run();
        }
      } else if (editor.isActive('link')) {
        if (providedText) {
          editor
            .chain()
            .focus()
            .extendMarkRange('link')
            .insertContent({
              type: 'text',
              text: providedText,
              marks: [{ type: 'link', attrs: { href: url } }],
            })
            .run();
        } else {
          editor.chain().focus().extendMarkRange('link').setLink({ href: url }).run();
        }
      } else {
        const label = providedText || url;
        editor
          .chain()
          .focus()
          .insertContent({
            type: 'text',
            text: label,
            marks: [{ type: 'link', attrs: { href: url } }],
          })
          .run();
      }
      emitSelectionState(editor, true);
      break;
    }

    case 'pastePlainText': {
      const normalized = (msg.text ?? '').replace(/\r\n/g, '\n').replace(/\r/g, '\n');
      if (normalized.length === 0) break;

      editor
        .chain()
        .focus()
        .command(({ tr, state, dispatch }) => {
          if (!dispatch) return true;
          const { from, to } = state.selection;
          const lines = normalized.split('\n');
          const paragraphType = state.schema.nodes.paragraph;
          const isInCode = Boolean(state.selection.$from.parent.type.spec.code);

          if (lines.length === 1 || isInCode || !paragraphType) {
            tr.insertText(normalized, from, to);
          } else {
            const nodes = lines.map((line) =>
              line.length > 0
                ? paragraphType.create(null, state.schema.text(line))
                : paragraphType.create()
            );
            tr.replaceRange(from, to, new Slice(Fragment.fromArray(nodes), 1, 1));
          }

          tr.scrollIntoView();
          dispatch(tr);
          return true;
        })
        .run();
      break;
    }

    case 'setTextColor':
      if (msg.color) {
        editor.chain().focus().setColor(msg.color).run();
      } else {
        editor.chain().focus().unsetColor().run();
      }
      emitSelectionState(editor, true);
      break;

    case 'setHighlightColor':
      if (msg.color) {
        editor.chain().focus().toggleHighlight({ color: msg.color }).run();
      } else {
        editor.chain().focus().unsetHighlight().run();
      }
      emitSelectionState(editor, true);
      break;

    case 'format':
      switch (msg.command) {
        case 'bold': editor.chain().focus().toggleBold().run(); break;
        case 'italic': editor.chain().focus().toggleItalic().run(); break;
        case 'underline': editor.chain().focus().toggleUnderline().run(); break;
        case 'strike': editor.chain().focus().toggleStrike().run(); break;
        case 'highlight': editor.chain().focus().toggleHighlight().run(); break;
        case 'bulletList': editor.chain().focus().toggleBulletList().run(); break;
        case 'orderedList': editor.chain().focus().toggleOrderedList().run(); break;
        case 'taskList': editor.chain().focus().toggleTaskList().run(); break;
        case 'heading1': editor.chain().focus().toggleHeading({ level: 1 }).run(); break;
        case 'heading2': editor.chain().focus().toggleHeading({ level: 2 }).run(); break;
        case 'heading3': editor.chain().focus().toggleHeading({ level: 3 }).run(); break;
        case 'codeBlock': editor.chain().focus().toggleCodeBlock().run(); break;
        case 'mathBlock': editor.chain().focus().toggleMathBlock().run(); break;
        case 'blockquote': editor.chain().focus().toggleBlockquote().run(); break;
        case 'alignLeft': setLineLayout(editor, { textAlign: null }); break;
        case 'alignCenter': setLineLayout(editor, { textAlign: 'center' }); break;
        case 'alignRight': setLineLayout(editor, { textAlign: 'right' }); break;
        case 'alignJustify': setLineLayout(editor, { textAlign: 'justify' }); break;
        case 'lineSpacing1': setLineLayout(editor, { lineSpacing: '1' }); break;
        case 'lineSpacing12': setLineLayout(editor, { lineSpacing: '1.2' }); break;
        case 'lineSpacing15': setLineLayout(editor, { lineSpacing: null }); break;
        case 'lineSpacing2': setLineLayout(editor, { lineSpacing: '2' }); break;
        case 'clearFormat':
          editor.chain().focus().unsetAllMarks().clearNodes().run();
          setLineLayout(editor, { textAlign: null, lineSpacing: null });
          break;
      }
      emitSelectionState(editor, true);
      break;
  }
});

// Tell C# host the editor is ready to receive initial content
postToHost({ type: 'ready' });
