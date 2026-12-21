import './styles.css';
import { Editor } from '@tiptap/core';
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
import { Markdown } from 'tiptap-markdown';

interface HostMessage {
  type:
    | 'load'
    | 'setTheme'
    | 'setTypography'
    | 'format'
    | 'setTextColor'
    | 'setHighlightColor'
    | 'insertImage'
    | 'insertLink'
    | 'pastePlainText';
  markdown?: string;
  theme?: string;
  fontFamily?: string;
  fontSize?: number;
  command?: string;
  color?: string;
  src?: string;
  url?: string;
  text?: string;
}

declare global {
  interface Window {
    chrome?: {
      webview?: {
        postMessage(message: unknown): void;
        addEventListener(type: 'message', listener: (ev: { data: HostMessage }) => void): void;
      };
    };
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

const isSafeUrl = (url: string): boolean => {
  const trimmed = url.trim();
  if (!trimmed) return false;
  const lower = trimmed.toLowerCase();
  return !lower.startsWith('javascript:') && !lower.startsWith('vbscript:') && !lower.startsWith('data:');
};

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
      handle.title = 'Arrastra para redimensionar';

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

const sendImageFileToHost = (file: File) => {
  const reader = new FileReader();
  reader.onload = () => {
    if (typeof reader.result === 'string') {
      postToHost({
        type: 'saveImageDataUrl',
        mimeType: file.type || 'image/png',
        dataUrl: reader.result,
      });
    }
  };
  reader.readAsDataURL(file);
};

let suppressUpdate = false;
let debounceHandle: number | undefined;
let selectionDebounceHandle: number | undefined;

const editorRoot = document.querySelector('#editor-root') as HTMLElement;

const emitSelectionState = (ed: Editor) => {
  window.clearTimeout(selectionDebounceHandle);
  selectionDebounceHandle = window.setTimeout(() => {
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
      textColor: textStyleAttrs.color ?? '',
    });
  }, 50);
};

const editor = new Editor({
  element: editorRoot,
  extensions: [
    StarterKit,
    Underline,
    TextStyle,
    Color,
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
    TaskItem.configure({ nested: true }),
    Placeholder.configure({
      placeholder: 'Escribe una nota… soporta Markdown, listas, enlaces e imágenes',
    }),
    Markdown.configure({
      html: true,
      tightLists: true,
      transformPastedText: true,
      transformCopiedText: true,
    }),
  ],
  content: '',
  onUpdate: ({ editor: ed }) => {
    if (suppressUpdate) return;
    window.clearTimeout(debounceHandle);
    debounceHandle = window.setTimeout(() => {
      const storage = ed.storage as Record<string, { getMarkdown?: () => string }>;
      const md = storage.markdown?.getMarkdown?.() ?? ed.getText();
      postToHost({ type: 'contentChanged', markdown: md });
    }, 180);
    emitSelectionState(ed);
  },
  onSelectionUpdate: ({ editor: ed }) => {
    emitSelectionState(ed);
  },
});

// Quick font-size scaling shortcuts (Ctrl + '+'/'=', Ctrl + '-', Ctrl + '0')
document.addEventListener(
  'keydown',
  (event: KeyboardEvent) => {
    if (!(event.ctrlKey || event.metaKey) || event.altKey) return;

    if (event.key === '+' || event.key === '=' || event.code === 'NumpadAdd') {
      event.preventDefault();
      postToHost({ type: 'fontSizeDelta', delta: 1 });
    } else if (event.key === '-' || event.code === 'NumpadSubtract') {
      event.preventDefault();
      postToHost({ type: 'fontSizeDelta', delta: -1 });
    } else if (event.key === '0' || event.code === 'Numpad0') {
      event.preventDefault();
      postToHost({ type: 'fontSizeDelta', delta: 0 });
    }
  },
  { capture: true }
);

// Intercept pasted images and delegate storage to the native C# host
document.addEventListener('paste', (event: ClipboardEvent) => {
  const items = event.clipboardData?.items;
  if (!items) return;

  for (const item of items) {
    if (item.type.startsWith('image/')) {
      event.preventDefault();
      const file = item.getAsFile();
      if (file) {
        sendImageFileToHost(file);
      }
      return;
    }
  }
});

// Intercept dragged-and-dropped image files
let dragDepth = 0;

const hasImageFiles = (dt: DataTransfer | null): boolean => {
  if (!dt) return false;
  if (dt.items && dt.items.length > 0) {
    for (const item of dt.items) {
      if (item.kind === 'file' && (item.type.startsWith('image/') || item.type === '')) {
        return true;
      }
    }
  }
  return Array.from(dt.types ?? []).includes('Files');
};

document.addEventListener('dragenter', (event: DragEvent) => {
  if (!hasImageFiles(event.dataTransfer)) return;
  event.preventDefault();
  dragDepth++;
  editorRoot.classList.add('is-drag-over');
});

document.addEventListener('dragover', (event: DragEvent) => {
  if (!hasImageFiles(event.dataTransfer)) return;
  event.preventDefault();
  if (event.dataTransfer) {
    event.dataTransfer.dropEffect = 'copy';
  }
});

document.addEventListener('dragleave', () => {
  dragDepth = Math.max(0, dragDepth - 1);
  if (dragDepth === 0) {
    editorRoot.classList.remove('is-drag-over');
  }
});

document.addEventListener('drop', (event: DragEvent) => {
  dragDepth = 0;
  editorRoot.classList.remove('is-drag-over');

  const files = event.dataTransfer?.files;
  if (!files || files.length === 0) return;

  const imageFiles = Array.from(files).filter((f) => f.type.startsWith('image/'));
  if (imageFiles.length === 0) return;

  event.preventDefault();
  event.stopPropagation();
  for (const imgFile of imageFiles) {
    sendImageFileToHost(imgFile);
  }
});

// Receive commands from the WPF host
window.chrome?.webview?.addEventListener('message', (event) => {
  const msg = event.data;
  if (!msg || typeof msg !== 'object') return;

  switch (msg.type) {
    case 'load':
      suppressUpdate = true;
      editor.commands.setContent(msg.markdown ?? '');
      suppressUpdate = false;
      if (msg.theme) document.documentElement.dataset.theme = msg.theme;
      emitSelectionState(editor);
      break;

    case 'setTheme':
      if (msg.theme) document.documentElement.dataset.theme = msg.theme;
      break;

    case 'setTypography':
      if (msg.fontFamily) {
        document.documentElement.style.setProperty('--font-family', msg.fontFamily);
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
        editor.chain().focus().unsetLink().run();
        break;
      }
      if (!isSafeUrl(url)) {
        break;
      }

      if (!editor.state.selection.empty) {
        editor.chain().focus().setLink({ href: url }).run();
      } else {
        const label = (msg.text ?? '').trim() || url;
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
      emitSelectionState(editor);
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
          const isInCodeBlock = state.selection.$from.parent.type.name === 'codeBlock';

          if (lines.length === 1 || isInCodeBlock || !paragraphType) {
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
      break;

    case 'setHighlightColor':
      if (msg.color) {
        editor.chain().focus().toggleHighlight({ color: msg.color }).run();
      } else {
        editor.chain().focus().unsetHighlight().run();
      }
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
        case 'blockquote': editor.chain().focus().toggleBlockquote().run(); break;
        case 'clearFormat': editor.chain().focus().unsetAllMarks().clearNodes().run(); break;
      }
      break;
  }
});

// Tell C# host the editor is ready to receive initial content
postToHost({ type: 'ready' });
