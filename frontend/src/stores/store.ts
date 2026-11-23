import { configureStore } from "@reduxjs/toolkit";
import workspaceReducer from "./workspace.slice";
import wmsReducer from "./wms.slice";
import { apiSyncMiddleware } from "./api-sync.middleware";

export const store = configureStore({ reducer: { workspace: workspaceReducer, wms: wmsReducer }, middleware: getDefaultMiddleware => getDefaultMiddleware().concat(apiSyncMiddleware) });
export type RootState = ReturnType<typeof store.getState>;
