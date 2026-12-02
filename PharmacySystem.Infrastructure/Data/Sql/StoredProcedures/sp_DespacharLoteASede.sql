USE [PharmacyDb]
GO

/****** Object:  StoredProcedure [dbo].[sp_DespacharLoteASede]    Script Date: 2/12/2026 10:07:35 ******/
SET ANSI_NULLS ON
GO

SET QUOTED_IDENTIFIER ON
GO

                CREATE   PROCEDURE [dbo].[sp_DespacharLoteASede]
                    @SedeId UNIQUEIDENTIFIER,
                    @LoteId UNIQUEIDENTIFIER,
                    @CantidadUnidades INT,
                    @PrecioVentaUnidad DECIMAL(18,2) = NULL,
                    @PrecioVentaBlister DECIMAL(18,2) = NULL,
                    @PrecioVentaCaja DECIMAL(18,2) = NULL,
                    @UsuarioId UNIQUEIDENTIFIER,
                    @EstadoEnTransito INT,
                    @TipoMovimientoSalida INT,
                    @FechaActual DATETIME2
                AS
                BEGIN
                    SET NOCOUNT ON;
                    SET XACT_ABORT ON;
                    IF @CantidadUnidades <= 0
                        THROW 51001, 'La cantidad a despachar debe ser mayor a cero.', 1;
                    BEGIN TRANSACTION;
                    -- 1. Validar Sede (existencia y estado activo)
                    DECLARE @NombreSede NVARCHAR(150);
                    DECLARE @SedeActiva BIT;
                    SELECT 
                        @NombreSede = Nombre,
                        @SedeActiva = Activa
                    FROM Sedes 
                    WHERE Id = @SedeId;
                    IF @NombreSede IS NULL
                        THROW 51002, 'La sede destino especificada no existe.', 1;
                    IF @SedeActiva = 0
                        THROW 51005, 'No se puede despachar mercadería a una sede que se encuentra inactiva.', 1;
                    -- 2. Bloquear fila de Almacén Central y obtener datos de Lote y Producto
                    DECLARE @InventarioCentralId UNIQUEIDENTIFIER;
                    DECLARE @StockAnteriorCentral INT;
                    DECLARE @CodigoLote NVARCHAR(100);
                    DECLARE @PrecioCostoUnitario DECIMAL(18,2);
                    DECLARE @PrecioProdUnidad DECIMAL(18,2);
                    DECLARE @PrecioProdBlister DECIMAL(18,2);
                    DECLARE @PrecioProdCaja DECIMAL(18,2);
                    DECLARE @UnidadesPorBlister INT;
                    DECLARE @UnidadesPorCaja INT;
                    SELECT 
                        @InventarioCentralId = iac.Id,
                        @StockAnteriorCentral = iac.StockFisicoUnidades,
                        @CodigoLote = l.CodigoLote,
                        @PrecioCostoUnitario = l.PrecioCostoUnitario,
                        @PrecioProdUnidad = p.PrecioUnidad,
                        @PrecioProdBlister = p.PrecioBlister,
                        @PrecioProdCaja = p.PrecioCaja,
                        @UnidadesPorBlister = p.UnidadesPorBlister,
                        @UnidadesPorCaja = p.UnidadesPorCaja
                    FROM InventariosAlmacenCentral iac WITH (UPDLOCK, ROWLOCK)
                    INNER JOIN Lotes l ON iac.LoteId = l.Id
                    INNER JOIN Productos p ON l.ProductoId = p.Id
                    WHERE iac.LoteId = @LoteId;
                    IF @InventarioCentralId IS NULL
                        THROW 51003, 'El lote especificado no tiene registro en el Almacén Central.', 1;
                    IF @StockAnteriorCentral < @CantidadUnidades
                    BEGIN
                        DECLARE @MsgStock NVARCHAR(300) = CONCAT('Stock insuficiente en Almacén Central para el lote ', @CodigoLote, '. Disponible: ', @StockAnteriorCentral, ', solicitado: ', @CantidadUnidades, '.');
                        THROW 51004, @MsgStock, 1;
                    END
                    -- 2.1 Validar que no se registren precios para presentaciones inexistentes (ej. jarabes sin blíster)
                    DECLARE @TieneBlister BIT = CASE WHEN @UnidadesPorBlister > 1 OR ISNULL(@PrecioProdBlister, 0) > 0 THEN 1 ELSE 0 END;
                    DECLARE @TieneCaja BIT = CASE WHEN @UnidadesPorCaja > 1 OR ISNULL(@PrecioProdCaja, 0) > 0 THEN 1 ELSE 0 END;
                    IF ISNULL(@PrecioVentaBlister, 0) > 0 AND @TieneBlister = 0
                        THROW 51006, 'Este producto no cuenta con presentación en blíster; el precio de blíster debe ser 0.', 1;
                    IF ISNULL(@PrecioVentaCaja, 0) > 0 AND @TieneCaja = 0
                        THROW 51007, 'Este producto no cuenta con presentación en caja; el precio de caja debe ser 0.', 1;
                    -- 3. Descontar stock en Almacén Central
                    DECLARE @StockNuevoCentral INT = @StockAnteriorCentral - @CantidadUnidades;
                    UPDATE InventariosAlmacenCentral
                    SET StockFisicoUnidades = @StockNuevoCentral,
                        FechaUltimaActualizacion = @FechaActual
                    WHERE Id = @InventarioCentralId;
                    -- 4. Insertar registro EnTransito en InventarioSedes (hereda precios del catálogo si son NULL o 0)
                    DECLARE @PrecioFinalUnidad DECIMAL(18,2) = CASE WHEN ISNULL(@PrecioVentaUnidad, 0) > 0 THEN @PrecioVentaUnidad ELSE @PrecioProdUnidad END;
                    DECLARE @PrecioFinalBlister DECIMAL(18,2) = CASE WHEN ISNULL(@PrecioVentaBlister, 0) > 0 THEN @PrecioVentaBlister ELSE @PrecioProdBlister END;
                    DECLARE @PrecioFinalCaja DECIMAL(18,2) = CASE WHEN ISNULL(@PrecioVentaCaja, 0) > 0 THEN @PrecioVentaCaja ELSE @PrecioProdCaja END;
                    INSERT INTO InventarioSedes (
                        Id, SedeId, LoteId, StockFisicoUnidades,
                        PrecioVentaUnidad, PrecioVentaBlister, PrecioVentaCaja,
                        CantidadDaniadaAcumulada, UltimaCantidadDaniada, Estado
                    )
                    VALUES (
                        NEWID(), @SedeId, @LoteId, @CantidadUnidades,
                        @PrecioFinalUnidad, @PrecioFinalBlister, @PrecioFinalCaja,
                        0, 0, @EstadoEnTransito
                    );
                    -- 5. Registrar SALIDA en Kardex del Almacén Central
                    DECLARE @RefSalida NVARCHAR(250) = CONCAT('Envío a sede: ', @NombreSede);
                    INSERT INTO TransaccionesKardex (
                        Id, SedeId, EsAlmacenCentral, LoteId, TipoMovimiento,
                        CantidadUnidades, StockAnteriorUnidades, StockNuevoUnidades,
                        PrecioCostoUnitario, Fecha, UsuarioId, ReferenciaDocumento
                    )
                    VALUES (
                        NEWID(), NULL, 1, @LoteId, @TipoMovimientoSalida,
                        @CantidadUnidades, @StockAnteriorCentral, @StockNuevoCentral,
                        @PrecioCostoUnitario, @FechaActual, @UsuarioId, @RefSalida
                    );
                    COMMIT TRANSACTION;
                END;
GO

