using System;
using System.Collections.Generic;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;

namespace LiveWall.WPF.ViewModels;

// Página de inicio: ViewModel
public partial class InicioVM : ObservableObject
{
    #region Texto
    [ObservableProperty] public partial String TxTTitle { get; set; } = Genr.AppName();
    [ObservableProperty] public partial String TxtStart { get; set; } = "Cargar al iniciar Windows";
    [ObservableProperty] public partial String TxtApply { get; set; } = "Aplicar";
    [ObservableProperty] public partial String TxtFiles { get; set; } = "Explorar";
    [ObservableProperty] public partial String TxtReset { get; set; } = "Reestablecer";
    #endregion

    #region ToolTip
    [ObservableProperty] public partial String TipMinim { get; set; } = "Minimizar";
    [ObservableProperty] public partial String TipClose { get; set; } = "Cerrar aplicación";
    [ObservableProperty] public partial String TipApply { get; set; } = "Aplicar fondo de pantalla";
    [ObservableProperty] public partial String TipFiles { get; set; } = "Explorar y seleccionar fondo de pantalla";
    [ObservableProperty] public partial String TipReset { get; set; } = "Reestablecer todo";
    #endregion
}
