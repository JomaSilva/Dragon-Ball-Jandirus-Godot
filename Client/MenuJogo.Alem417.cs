namespace Jandirus.Client;

public partial class MenuJogo
{
	// (2026-12-16, o pedido 417) Abre o painel de sagas sem acordar nem selecionar um oponente avulso.
	internal void AbrirSagas417(GameClient cli)
	{
		_aberto412 = true;
		_pagina412 = 0;
		_editor412 = -1;
		cli.Ofertas412 = null;
		_assinaturas.Remove("World");
		Abrir();
		IrPara("World");
		cli.SendVerbo("mundo412", "alem");
	}
}
