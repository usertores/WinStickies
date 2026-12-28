import { InputRule, type Editor } from '@tiptap/core';
import CodeBlock from '@tiptap/extension-code-block';
import type { Node as ProseNode } from '@tiptap/pm/model';
import { Plugin, Selection } from '@tiptap/pm/state';
import { Decoration, DecorationSet } from '@tiptap/pm/view';

// A LaTeX formula, stored as "$$ … $$" and shown rendered. While the cursor is inside, its source
// can be edited above the result.

declare module '@tiptap/core' {
  interface Commands<ReturnType> {
    mathBlock: {
      toggleMathBlock: () => ReturnType;
    };
  }
}

type KatexModule = typeof import('./katex');
let katex: KatexModule | undefined;
let katexLoading: Promise<KatexModule> | undefined;

const loadKatex = () =>
  (katexLoading ??= import('./katex').then((module) => (katex = module)));

// The block already is the formula, so "$$" typed or pasted inside it is redundant and would end it early.
const mathSource = (node: ProseNode): string => node.textContent.replace(/\$\$/g, '').trim();

const escapeHtml = (text: string): string =>
  text.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;');

// Formulas typed as plain lines were saved as separate, escaped paragraphs.
const fromParagraphs = (text: string): string =>
  text
    .replace(/\n\s*\n/g, '\n')
    .replace(/\\([!-/:-@[-`{-~])/g, '$1')
    .replace(/&lt;/g, '<')
    .replace(/&gt;/g, '>')
    .replace(/&amp;/g, '&');

interface BlockState {
  src: string;
  line: number;
  blkIndent: number;
  bMarks: number[];
  eMarks: number[];
  tShift: number[];
  sCount: number[];
  getLines(begin: number, end: number, indent: number, keepLastLF: boolean): string;
  push(type: string, tag: string, nesting: number): { content: string; map: [number, number] | null; block: boolean };
}

interface MarkdownIt {
  block: {
    ruler: {
      before(
        name: string,
        ruleName: string,
        rule: (state: BlockState, start: number, end: number, silent: boolean) => boolean,
        options: { alt: string[] }
      ): void;
    };
  };
  renderer: { rules: Record<string, (tokens: Array<{ content: string }>, index: number) => string> };
}

const mathRule = (state: BlockState, start: number, end: number, silent: boolean): boolean => {
  const line = (index: number) =>
    state.src.slice(state.bMarks[index] + state.tShift[index], state.eMarks[index]).trim();

  if (state.sCount[start] - state.blkIndent >= 4) return false;

  const first = line(start);
  let next = start + 1;
  let content: string;

  if (first === '$$') {
    while (next < end && line(next) !== '$$') {
      if (line(next) && state.sCount[next] < state.blkIndent) return false;
      next++;
    }
    if (next >= end) return false;

    const body = state.getLines(start + 1, next, state.blkIndent, false);
    content = body.startsWith('\n') ? fromParagraphs(body) : body;
    next++;
  } else {
    const oneLine = /^\$\$(.+)\$\$$/.exec(first);
    if (!oneLine) return false;
    content = oneLine[1];
  }

  if (silent) return true;

  state.line = next;
  const token = state.push('math_block', 'pre', 0);
  token.block = true;
  token.content = content.trim();
  token.map = [start, next];
  return true;
};

const editFormula = (editor: Editor, pos: number, size: number) => {
  editor
    .chain()
    .setTextSelection(pos + 1 + size)
    .focus()
    .run();
};

// Keeps the first `length` characters and moves on to the line below, adding it only when there is none to type in.
const leaveFormula = (editor: Editor, length: number): boolean =>
  editor
    .chain()
    .command(({ tr }) => {
      const { $from } = tr.selection;
      tr.delete($from.start() + length, $from.end());
      return true;
    })
    .command(({ tr, commands }) => {
      const after = tr.selection.$from.after();
      const next = tr.doc.nodeAt(after);
      if (next?.type.name !== 'paragraph' || next.content.size > 0) return commands.exitCode();
      tr.setSelection(Selection.near(tr.doc.resolve(after))).scrollIntoView();
      return true;
    })
    .run();

export const MathBlock = CodeBlock.extend({
  name: 'mathBlock',

  // Has to win over the code block, which takes every <pre>.
  priority: 110,

  addAttributes() {
    return {};
  },

  parseHTML() {
    return [{ tag: 'pre[data-type="math-block"]', priority: 60, preserveWhitespace: 'full' }];
  },

  renderHTML() {
    return ['pre', { 'data-type': 'math-block' }, 0];
  },

  addCommands() {
    return {
      toggleMathBlock:
        () =>
        ({ commands }) =>
          commands.toggleNode(this.name, 'paragraph'),
    };
  },

  addKeyboardShortcuts() {
    const { 'Mod-Alt-c': _toggleCode, ...inherited } = this.parent?.() ?? {};

    // The source is hidden until the cursor is in it, so the browser would step over the formula.
    const enterFormula = (dir: 'up' | 'down' | 'left' | 'right') => () => {
      const { state, view } = this.editor;
      const { empty, $head } = state.selection;
      if (!empty || !$head.parent.isTextblock || $head.parent.type === this.type) return false;
      if (!view.endOfTextblock(dir)) return false;

      const forward = dir === 'down' || dir === 'right';
      const target = Selection.near(state.doc.resolve(forward ? $head.after() : $head.before()), forward ? 1 : -1);
      if (target.$head.parent.type !== this.type) return false;

      view.dispatch(state.tr.setSelection(target).scrollIntoView());
      return true;
    };

    const leaveOnArrowDown = inherited.ArrowDown;
    const enterOnArrowDown = enterFormula('down');

    return {
      ...inherited,
      'Mod-Alt-m': () => this.editor.commands.toggleMathBlock(),
      ArrowUp: enterFormula('up'),
      ArrowDown: (props) => enterOnArrowDown() || (leaveOnArrowDown?.(props) ?? false),
      ArrowLeft: enterFormula('left'),
      ArrowRight: enterFormula('right'),

      // A blank line means nothing in a formula, so Enter on one leaves, like at the end of a list.
      // A closing "$$" leaves too, as it does in Markdown.
      Enter: () => {
        const { $from, empty } = this.editor.state.selection;
        if (!empty || $from.parent.type !== this.type) return false;

        const text = $from.parent.textContent;
        if (!text.trim()) return this.editor.chain().command(({ tr }) => !!tr.delete($from.start(), $from.end())).toggleMathBlock().run();

        const before = text.slice(0, $from.parentOffset);
        if (text.slice($from.parentOffset).trim() || !/(?:\n[^\S\n]*|\$\$\s*)$/.test(before)) return false;

        return leaveFormula(this.editor, before.replace(/(?:\s|\$\$)*$/, '').length);
      },
    };
  },

  // "$$" or "$$ … $$" followed by a space or Enter.
  addInputRules() {
    return [
      new InputRule({
        find: /^\$\$(?:(.+)\$\$)?[\s\n]$/,
        handler: ({ state, range, match }) => {
          const $start = state.doc.resolve(range.from);
          if (!$start.node(-1).canReplaceWith($start.index(-1), $start.indexAfter(-1), this.type)) {
            return null;
          }
          state.tr
            .delete(range.from, range.to)
            .setBlockType(range.from, range.from, this.type)
            .insertText(match[1] ?? '', range.from);
        },
      }),
    ];
  },

  addStorage() {
    return {
      markdown: {
        serialize(
          state: {
            write: (text?: string) => void;
            text: (text: string, escape?: boolean) => void;
            ensureNewLine: () => void;
            closeBlock: (node: ProseNode) => void;
          },
          node: ProseNode
        ) {
          state.write('$$\n');
          state.text(mathSource(node), false);
          state.ensureNewLine();
          state.write('$$');
          state.closeBlock(node);
        },
        parse: {
          // Runs before every parse, always on the same parser.
          setup(markdownit: MarkdownIt) {
            if (markdownit.renderer.rules.math_block) return;
            markdownit.block.ruler.before('fence', 'math_block', mathRule, {
              alt: ['paragraph', 'reference', 'blockquote', 'list'],
            });
            markdownit.renderer.rules.math_block = (tokens, index) =>
              `<pre data-type="math-block">${escapeHtml(tokens[index].content)}</pre>`;
          },
        },
      },
    };
  },

  addProseMirrorPlugins() {
    return [
      new Plugin({
        props: {
          decorations: (state) => {
            const { $from, $to } = state.selection;
            if ($from.parent.type !== this.type || !$from.sameParent($to)) return null;
            return DecorationSet.create(state.doc, [
              Decoration.node($from.before(), $from.after(), { class: 'is-editing' }),
            ]);
          },
        },
      }),
    ];
  },

  addNodeView() {
    return ({ editor, node, getPos }) => {
      let currentNode = node;
      let rendered: string | null = null;

      const dom = document.createElement('div');
      dom.className = 'math-block';

      const source = document.createElement('pre');
      source.className = 'math-source';
      source.spellcheck = false;
      const contentDOM = document.createElement('code');
      source.appendChild(contentDOM);

      const preview = document.createElement('div');
      preview.className = 'math-preview';
      preview.contentEditable = 'false';

      const renderPreview = () => {
        const tex = mathSource(currentNode);
        source.classList.toggle('is-blank', currentNode.content.size === 0);
        if (tex === rendered) return;

        preview.classList.toggle('is-blank', !tex);
        if (!tex) {
          rendered = tex;
          preview.textContent = 'Empty formula';
          return;
        }

        if (!katex) {
          if (rendered === null) preview.textContent = tex;
          loadKatex().then(renderPreview, (error) => console.error('KaTeX failed to load', error));
          return;
        }

        rendered = tex;
        katex.render(tex, preview, { displayMode: true, throwOnError: false, strict: false, maxSize: 50 });
      };

      preview.addEventListener('mousedown', (event) => event.preventDefault());
      preview.addEventListener('click', () => {
        const pos = typeof getPos === 'function' ? getPos() : undefined;
        if (typeof pos === 'number') editFormula(editor as Editor, pos, currentNode.content.size);
      });

      dom.append(source, preview);
      renderPreview();

      return {
        dom,
        contentDOM,
        update(updatedNode) {
          if (updatedNode.type !== currentNode.type) return false;
          currentNode = updatedNode;
          renderPreview();
          return true;
        },
        stopEvent: (event) => preview.contains(event.target as Node),
        ignoreMutation: (mutation) => mutation.type !== 'selection' && !contentDOM.contains(mutation.target),
      };
    };
  },
});
