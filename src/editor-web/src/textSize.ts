import { Extension, type Editor } from '@tiptap/core';
import Heading from '@tiptap/extension-heading';
import Paragraph from '@tiptap/extension-paragraph';
import type { Mark, Node as ProseNode } from '@tiptap/pm/model';
import { Plugin, type Transaction } from '@tiptap/pm/state';

// Text sizing as in macOS Stickies: every line has a size of its own, empty or not.

const MIN_FONT_PX = 8;
const MAX_FONT_PX = 72;

const sizeAttribute = (name: string) => ({
  default: null,
  parseHTML: (element: HTMLElement) => element.style.fontSize || null,
  renderHTML: (attributes: Record<string, unknown>) =>
    attributes[name] ? { style: `font-size: ${attributes[name]}` } : {},
});

const textSize = (marks: readonly Mark[] | null | undefined): string | null =>
  (marks?.find((mark) => mark.type.name === 'textStyle')?.attrs.fontSize as string) || null;

// A line whose text is all resized takes the largest of those sizes, so that its height follows.
const lineSizeFor = (block: ProseNode): string | null => {
  let largest = 0;
  let hasText = false;
  let allSized = true;
  block.forEach((child) => {
    if (!child.isText) return;
    hasText = true;
    const size = parseFloat(textSize(child.marks) ?? '');
    if (size) largest = Math.max(largest, size);
    else allSized = false;
  });
  if (!hasText) return block.attrs.lineSize as string | null;
  return allSized ? `${largest}px` : null;
};

const styleAttribute = (name: string, property: 'textAlign' | 'lineHeight', css: string) => ({
  default: null,
  parseHTML: (element: HTMLElement) => element.style[property] || null,
  renderHTML: (attributes: Record<string, unknown>) =>
    attributes[name] ? { style: `${css}: ${attributes[name]}` } : {},
});

export const TextSize = Extension.create({
  name: 'textSize',

  addGlobalAttributes() {
    return [
      { types: ['textStyle'], attributes: { fontSize: sizeAttribute('fontSize') } },
      {
        types: ['paragraph', 'heading'],
        attributes: {
          lineSize: sizeAttribute('lineSize'),
          textAlign: styleAttribute('textAlign', 'textAlign', 'text-align'),
          lineSpacing: styleAttribute('lineSpacing', 'lineHeight', 'line-height'),
        },
      },
    ];
  },

  addProseMirrorPlugins() {
    return [
      new Plugin({
        appendTransaction(transactions, _oldState, state) {
          let tr: Transaction | null = null;

          if (transactions.some((transaction) => transaction.docChanged)) {
            state.doc.descendants((node, pos) => {
              if (!node.isTextblock) return true;
              if ('lineSize' in node.attrs && node.content.size > 0) {
                const size = lineSizeFor(node);
                if (size !== node.attrs.lineSize) (tr ??= state.tr).setNodeAttribute(pos, 'lineSize', size);
              }
              return false;
            });
          }

          // On an empty line, the line's size and the size of what gets typed there are the same thing.
          let storedMarks = state.storedMarks;
          const { empty, $from } = state.selection;
          if (empty && $from.parent.content.size === 0 && 'lineSize' in $from.parent.attrs) {
            const typed = textSize(storedMarks);
            const line = $from.parent.attrs.lineSize as string | null;
            if (typed && typed !== line) {
              (tr ??= state.tr).setNodeAttribute($from.before(), 'lineSize', typed);
            } else if (!typed && line) {
              tr ??= state.tr;
              const type = state.schema.marks.textStyle;
              const marks = storedMarks ?? $from.marks();
              storedMarks = type.create({ ...type.isInSet(marks)?.attrs, fontSize: line }).addToSet(marks);
            }
          }

          // Changing the document drops the stored marks, so they are put back last.
          if (tr && storedMarks) tr.setStoredMarks(storedMarks);
          return tr;
        },
      }),
    ];
  },
});

// Markdown has no alignment or line spacing, and no empty lines, so those are written as HTML to
// survive reopening the note.
const lineStyle = (node: ProseNode): string =>
  [
    node.attrs.lineSize && `font-size: ${node.attrs.lineSize}`,
    node.attrs.textAlign && `text-align: ${node.attrs.textAlign}`,
    node.attrs.lineSpacing && `line-height: ${node.attrs.lineSpacing}`,
  ]
    .filter(Boolean)
    .join('; ');

// A line with text stays Markdown; an empty marker in front of it carries its layout.
const layoutMarker = (node: ProseNode): string => {
  const layout = node.attrs.textAlign || node.attrs.lineSpacing;
  return layout ? `<span data-line="${lineStyle(node)}"></span>` : '';
};

type MarkdownState = {
  write: (text?: string) => void;
  renderInline: (node: ProseNode, fromBlockStart?: boolean) => void;
  closeBlock: (node: ProseNode) => void;
};

export const MarkdownHeading = Heading.extend({
  addStorage() {
    return {
      markdown: {
        serialize(state: MarkdownState, node: ProseNode) {
          state.write(`${'#'.repeat(node.attrs.level as number)} ${layoutMarker(node)}`);
          state.renderInline(node, false);
          state.closeBlock(node);
        },
        parse: {
          // Gives each marked line its layout back, then drops the marker.
          updateDOM(element: HTMLElement) {
            element.querySelectorAll('span[data-line]').forEach((marker) => {
              const line = marker.closest<HTMLElement>('p, h1, h2, h3, h4, h5, h6, li');
              if (line) line.style.cssText += `;${marker.getAttribute('data-line')}`;
              marker.remove();
            });
          },
        },
      },
    };
  },
});

export const MarkdownParagraph = Paragraph.extend({
  addStorage() {
    return {
      markdown: {
        serialize(state: MarkdownState, node: ProseNode, parent: ProseNode) {
          // Copied text is serialized from a bare fragment, which has no type.
          const container = (parent as Partial<ProseNode>).type?.name;
          if (node.childCount > 0) {
            const marker = layoutMarker(node);
            if (marker) state.write(marker);
            state.renderInline(node, !marker);
          } else {
            const style = lineStyle(node);
            // List syntax already keeps an empty item, and an empty note stays empty.
            const keptByList = container === 'taskItem' || (container === 'listItem' && !style);
            const emptyNote = container === 'doc' && parent.childCount === 1 && !style;
            if (!keptByList && !emptyNote) {
              state.write(style ? `<p style="${style}"></p>` : '<p></p>');
            }
          }
          state.closeBlock(node);
        },
        parse: {},
      },
    };
  },
});

// Aligns or spaces every selected line. The defaults (left, 1.5) are stored as nothing.
export const setLineLayout = (editor: Editor, layout: { textAlign?: string | null; lineSpacing?: string | null }) => {
  editor.chain().focus().updateAttributes('paragraph', layout).updateAttributes('heading', layout).run();
};

// Ctrl +/-/0 resizes the selected lines and text, or the current empty line and what is typed next.
export const resizeSelection = (editor: Editor, delta: number) => {
  const { state, view } = editor;
  const type = state.schema.marks.textStyle;
  const { from, to, empty, $from } = state.selection;
  const tr = state.tr;

  const rendered = (dom: Node | null): number =>
    parseFloat(getComputedStyle((dom instanceof HTMLElement ? dom : dom?.parentElement) ?? view.dom).fontSize);

  const nextSize = (current: unknown, dom: () => Node | null): string | null => {
    if (delta === 0) return null;
    const size = parseFloat(String(current ?? '')) || rendered(dom());
    return `${Math.min(MAX_FONT_PX, Math.max(MIN_FONT_PX, Math.round(size) + delta))}px`;
  };

  // Returns the run's new text style, or null when nothing but the default is left.
  const restyle = (mark: Mark | undefined, fontSize: string | null): Mark | null => {
    const attrs = { ...mark?.attrs, fontSize };
    return Object.values(attrs).some(Boolean) ? type.create(attrs) : null;
  };

  const resizeEmptyLine = (node: ProseNode, pos: number): string | null => {
    const size = nextSize(node.attrs.lineSize, () => view.nodeDOM(pos));
    tr.setNodeAttribute(pos, 'lineSize', size);
    return size;
  };

  if (empty) {
    if (!$from.parent.type.allowsMarkType(type)) return;
    const mark = type.isInSet(state.storedMarks ?? $from.marks());
    const size =
      $from.parent.content.size === 0 && 'lineSize' in $from.parent.attrs
        ? resizeEmptyLine($from.parent, $from.before())
        : nextSize(mark?.attrs.fontSize, () => view.domAtPos(from, 1).node);
    const next = restyle(mark, size);
    if (next) tr.addStoredMark(next);
    else tr.removeStoredMark(type);
  } else {
    state.doc.nodesBetween(from, to, (node, pos, parent) => {
      if (node.isTextblock && node.content.size === 0 && 'lineSize' in node.attrs) {
        // Like a line break, an empty line is selected when the selection runs past it.
        if (pos + 1 >= from && pos + 1 < to) resizeEmptyLine(node, pos);
        return false;
      }
      if (!node.isText || !parent?.type.allowsMarkType(type)) return true;

      const start = Math.max(pos, from);
      const end = Math.min(pos + node.nodeSize, to);
      const mark = type.isInSet(node.marks);
      const next = restyle(mark, nextSize(mark?.attrs.fontSize, () => view.domAtPos(start, 1).node));
      if (next) tr.addMark(start, end, next);
      else tr.removeMark(start, end, type);
      return true;
    });
  }

  view.dispatch(tr);
};
