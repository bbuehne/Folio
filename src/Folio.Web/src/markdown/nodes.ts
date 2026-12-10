// mdast node types added by Folio's in-repo syntax extensions (ADR 0210), and the type-map
// registrations that let mdast, micromark, mdast-util-to-markdown and mdast-util-to-hast see them.

import type { Literal, Parent, PhrasingContent } from 'mdast';

/** `~text~`: subscript. Content is plain text with backslash escapes (no nested markup). */
export interface Subscript extends Parent {
  type: 'subscript';
  children: PhrasingContent[];
}

/** `^text^`: superscript. Content is plain text with backslash escapes (no nested markup). */
export interface Superscript extends Parent {
  type: 'superscript';
  children: PhrasingContent[];
}

/** `==text==`: highlight. Content is phrasing (emphasis, code, links nest inside). */
export interface Mark extends Parent {
  type: 'mark';
  children: PhrasingContent[];
}

/** `*[HTML]: Hyper Text Markup Language`: an abbreviation definition (not rendered itself). */
export interface AbbrDefinition extends Literal {
  type: 'abbrDefinition';
  /** The abbreviation as written between the brackets, escapes decoded. */
  label: string;
  /** The expansion; empty string when the definition has no text after the colon. */
  value: string;
}

declare module 'mdast' {
  interface PhrasingContentMap {
    subscript: Subscript;
    superscript: Superscript;
    mark: Mark;
  }
  interface RootContentMap {
    subscript: Subscript;
    superscript: Superscript;
    mark: Mark;
    abbrDefinition: AbbrDefinition;
  }
  interface BlockContentMap {
    abbrDefinition: AbbrDefinition;
  }
}

declare module 'micromark-util-types' {
  interface TokenTypeMap {
    subscript: 'subscript';
    subscriptMarker: 'subscriptMarker';
    subscriptText: 'subscriptText';
    superscript: 'superscript';
    superscriptMarker: 'superscriptMarker';
    superscriptText: 'superscriptText';
    mark: 'mark';
    markSequence: 'markSequence';
    markSequenceTemporary: 'markSequenceTemporary';
    markText: 'markText';
    abbrDefinition: 'abbrDefinition';
    abbrDefinitionMarker: 'abbrDefinitionMarker';
    abbrDefinitionLabel: 'abbrDefinitionLabel';
    abbrDefinitionValue: 'abbrDefinitionValue';
  }
}

declare module 'mdast-util-to-markdown' {
  interface ConstructNameMap {
    subscript: 'subscript';
    superscript: 'superscript';
    mark: 'mark';
    abbrDefinition: 'abbrDefinition';
  }
}
