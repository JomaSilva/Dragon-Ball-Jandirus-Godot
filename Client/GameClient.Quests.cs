using Jandirus.Net;
using LiteNetLib.Utils;

namespace Jandirus.Client;

// (2026-12-14, o pedido 377) A lista inteira substitui a anterior. O primeiro pacote pode chegar antes de nascer o HUD.
public partial class GameClient
{
	public QuestsState Quests { get; private set; } = new([]);
	public event Action? QuestsMudaram;

	private void AplicarQuests(QuestsState estado)
	{
		Quests = estado;
		QuestsMudaram?.Invoke();
	}

	private void LerQuests(NetDataReader reader) => AplicarQuests(FioDasQuests.Ler(reader));
	private void EsquecerAsQuests() => AplicarQuests(new([]));
	internal void PorQuestsDeTeste(QuestsState estado) => AplicarQuests(estado);

	// (2026-12-14, o pedido 377) O robo de janelas monta e desfaz um convite na pilha pelo mesmo aviso do pacote.
	internal void PorPedidosDasQuestsDeTeste(List<PedidoInfo> pedidos)
	{
		Pedidos = pedidos;
		PedidosMudaram?.Invoke();
	}
}
