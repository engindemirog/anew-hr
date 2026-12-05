namespace AnewHr.Application.Common.Engine;

/// <summary>
/// What an engine call may send to a provider (spec 0013, Clarify, The prompt boundary; S2, S7): a type made only of
/// permitted parts — <see cref="PromptText"/> from a listed source, numbers, <c>bool</c>, choices from a fixed list
/// (enums), lists of these, and other prompt inputs. No <c>string</c>, no date or time, no id, no entity and no member
/// named like a person's identity (name, e-mail, phone, consent, birth date, age, gender, photo) can be part of one:
/// architecture rule A9 (PromptBoundaryTests) fails the build if a prompt input tries. A type that cannot hold
/// personal data cannot leak it.
/// </summary>
public interface IPromptInput;
