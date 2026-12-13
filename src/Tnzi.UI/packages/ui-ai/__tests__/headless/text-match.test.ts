import { describe, expect, it } from 'vitest'
import {
  MatchTier,
  highlightSegments,
  matchRanges,
  matchTerm,
  recencyBucket,
  withinOneEdit,
  wordSpans,
} from '../../src/headless/text-match'

describe('matchTerm', () => {
  it('ranks exact, whole word, prefix, word boundary, substring and typo in that order', () => {
    expect(matchTerm('Git', 'git')?.tier).toBe(MatchTier.Exact)
    expect(matchTerm('Open Git log', 'git')?.tier).toBe(MatchTier.Word)
    expect(matchTerm('GitHub sync', 'git')?.tier).toBe(MatchTier.Prefix)
    expect(matchTerm('Open GitHub', 'git')?.tier).toBe(MatchTier.Boundary)
    expect(matchTerm('myGitHubRepo', 'hub')?.tier).toBe(MatchTier.Boundary)
    expect(matchTerm('legitimate', 'git')?.tier).toBe(MatchTier.Substring)
    expect(matchTerm('Deployments', 'deplyoments')?.tier).toBe(MatchTier.Typo)
  })

  it('gives where the term was found, preferring the best occurrence', () => {
    expect(matchTerm('digit Git', 'git')).toEqual({ tier: MatchTier.Word, start: 6, end: 9 })
    expect(matchTerm('  Git  ', 'git')).toEqual({ tier: MatchTier.Exact, start: 2, end: 5 })
  })

  it('forgives one typo only in a Latin term of five letters or more', () => {
    expect(matchTerm('Settings', 'setings')?.tier).toBe(MatchTier.Typo)
    expect(matchTerm('Settings', 'sertings')?.tier).toBe(MatchTier.Typo)
    expect(matchTerm('Settings', 'sett1ngs')).toBeNull()
    expect(matchTerm('Theme', 'tehme')?.tier).toBe(MatchTier.Typo)
    expect(matchTerm('Tags', 'tgas')).toBeNull()
    expect(matchTerm('Settings', 'setxyngs')).toBeNull()
    expect(matchTerm('Settings', 'setings', { typos: false })).toBeNull()
    /* While typing: the start of a longer word, one letter off. */
    expect(matchTerm('Notifications', 'notfic')?.tier).toBe(MatchTier.Typo)
  })

  it('matches Chinese by character, no pinyin', () => {
    expect(matchTerm('修改登录页', '登录')?.tier).toBe(MatchTier.Substring)
    expect(matchTerm('登录页设置', '登录')?.tier).toBe(MatchTier.Prefix)
    expect(matchTerm('登录', '登录')?.tier).toBe(MatchTier.Exact)
    expect(matchTerm('额度 quota', '额度')?.tier).toBe(MatchTier.Word)
    expect(matchTerm('登录', 'denglu')).toBeNull()
  })

  it('can ask short Latin terms to be whole words', () => {
    expect(matchTerm('Email', 'ai', { wholeWordBelow: 3 })).toBeNull()
    expect(matchTerm('AI models', 'ai', { wholeWordBelow: 3 })?.tier).toBe(MatchTier.Word)
    expect(matchTerm('Email', 'mai', { wholeWordBelow: 3 })?.tier).toBe(MatchTier.Substring)
    expect(matchTerm('邮件', '邮', { wholeWordBelow: 3 })?.tier).toBe(MatchTier.Prefix)
  })

  it('finds nothing for an empty term or text', () => {
    expect(matchTerm('', 'a')).toBeNull()
    expect(matchTerm('abc', '  ')).toBeNull()
  })
})

describe('helpers', () => {
  it('withinOneEdit takes a change, an insertion, a deletion or a swap', () => {
    expect(withinOneEdit('quota', 'quota')).toBe(true)
    expect(withinOneEdit('quota', 'qoota')).toBe(true)
    expect(withinOneEdit('quota', 'quot')).toBe(true)
    expect(withinOneEdit('quota', 'quotas')).toBe(true)
    expect(withinOneEdit('quota', 'qutoa')).toBe(true)
    expect(withinOneEdit('quota', 'qtoua')).toBe(false)
    expect(withinOneEdit('quota', 'qu')).toBe(false)
  })

  it('wordSpans splits on punctuation, camelCase and script changes', () => {
    const words = (text: string) => wordSpans(text).map((s) => text.slice(s.start, s.end))
    expect(words('Open myGitHub-repo')).toEqual(['Open', 'my', 'Git', 'Hub', 'repo'])
    expect(words('用量quota页')).toEqual(['用量', 'quota', '页'])
  })

  it('matchRanges merges touching hits and highlightSegments cuts the text at them', () => {
    const ranges = matchRanges('Git status', ['git', 'stat'])
    expect(ranges).toEqual([{ start: 0, end: 3 }, { start: 4, end: 8 }])
    expect(highlightSegments('Git status', ranges)).toEqual([
      { text: 'Git', hit: true },
      { text: ' ', hit: false },
      { text: 'stat', hit: true },
      { text: 'us', hit: false },
    ])
    expect(matchRanges('abcdef', ['abc', 'cde'])).toEqual([{ start: 0, end: 5 }])
    expect(highlightSegments('plain', [])).toEqual([{ text: 'plain', hit: false }])
  })

  it('recencyBucket buckets by hour, day, week and month', () => {
    const now = Date.UTC(2026, 0, 31)
    expect(recencyBucket(now - 60_000, now)).toBe(4)
    expect(recencyBucket(new Date(now - 5 * 3_600_000), now)).toBe(3)
    expect(recencyBucket(new Date(now - 3 * 86_400_000).toISOString(), now)).toBe(2)
    expect(recencyBucket(now - 20 * 86_400_000, now)).toBe(1)
    expect(recencyBucket(now - 90 * 86_400_000, now)).toBe(0)
    expect(recencyBucket(undefined, now)).toBe(0)
    expect(recencyBucket('not a date', now)).toBe(0)
  })
})
