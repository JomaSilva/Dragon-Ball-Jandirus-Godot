using Godot;

namespace Jandirus.Client;

/// <summary>
/// **O BONECO DO JOGADOR, PRA O ROSTO DO PAINEL** (o pedido 277, 2026-12-01). O painel do canto desenha o rosto atual do personagem lendo
/// a pilha de camadas do boneco do MUNDO (ver `CharacterVisual.Rosto.cs` e `RostoNoPainel`), e o boneco mora aqui.
///
/// NULO ENQUANTO NAO HA CORPO: o corpo do jogador so nasce no `AoEntrar`, e o painel pode perguntar antes disso. Quem guarda o que esta
/// porta devolve confere se ainda vale (`IsInstanceValid`) e pergunta de novo.
/// </summary>
public partial class World
{
	/// <summary>O boneco do meu proprio corpo, ou nulo enquanto ele nao existe.</summary>
	public CharacterVisual? BonecoDoJogador =>
		_local != null && IsInstanceValid(_local) ? _local.GetNodeOrNull<CharacterVisual>("Visual") : null;
}
