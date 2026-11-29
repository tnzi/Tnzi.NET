import { describe, it, expect } from 'vitest';
import { legacyTokensToCommon } from '../../src/theme/tokens';

/**
 * The flat keys of appearance snapshots saved before the theme object: read,
 * never written. Each becomes the `common` key of the token it named.
 */
describe('legacyTokensToCommon', () => {
  it('turns each flat key into the common key of its variable', () => {
    expect(legacyTokensToCommon({ accent: '#7c3aed', userBubble: '#eee', codeBg: '#101014' })).toEqual({
      accent: '#7c3aed',
      chatUserBg: '#eee',
      codeBg: '#101014',
    });
  });

  it('sends a replaced token to its successor', () => {
    expect(legacyTokensToCommon({ modalRadius: '4px', radiusLg: '14px', accentContrast: '#000' })).toEqual({
      radiusModal: '4px',
      radiusSurface: '14px',
      fillPrimary: '#000',
    });
  });

  it('skips empty values and keys that name nothing', () => {
    expect(legacyTokensToCommon({ bg: undefined, nothing: 'x' } as never)).toEqual({});
  });
});
